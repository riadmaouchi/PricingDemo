using Microsoft.Coyote.Specifications;
using Microsoft.Extensions.Time.Testing;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(ActionsOfATurn))]
public static class AssistantActionsConcurrencyScenarios
{
    private static readonly AssistedTrader Ada = new("ada", "Ada");
    private static readonly Guid Request = Guid.Parse("0199a000-0000-7000-8000-000000000007");

    private sealed class Desk : IDeskControls, IActionProposals, IAgentSwitch, IAgentSettings
    {
        private readonly object gate = new();
        private readonly List<ActionProposal> kept = [];

        public int Runs { get; private set; }

        public ActionProposal[] Kept
        {
            get
            {
                lock (gate)
                {
                    return [.. kept];
                }
            }
        }

        public async Task<ControlledRequest?> DescribeRequestAsync(Guid requestId)
        {
            await Task.Yield();
            return new ControlledRequest(12, true, 3, 0, CanBePulled: true, CanBeResumed: false, CanBePriced: true);
        }

        public Task<HeldMarks?> DescribeMarksAsync(string underlyingSymbol, DateOnly expiryDate) => Task.FromResult<HeldMarks?>(null);

        public Task<bool> IsDeskHaltedAsync() => Task.FromResult(false);

        public async Task<bool> RunAsync(ProposedAction action, string decidedBy)
        {
            await Task.Yield();
            lock (gate)
            {
                Runs++;
            }

            return true;
        }

        public async Task KeepAsync(ActionProposal proposal)
        {
            await Task.Yield();
            lock (gate)
            {
                kept.Add(proposal);
            }
        }

        public async Task<ActionProposal?> ReadAsync(string trader, Guid id)
        {
            await Task.Yield();
            return Kept.SingleOrDefault(proposal => proposal.Id == id);
        }

        public async Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader)
        {
            await Task.Yield();
            return Kept;
        }

        public async Task<bool> ReplaceAsync(ActionProposal held, ActionProposal next)
        {
            await Task.Yield();
            lock (gate)
            {
                var index = kept.IndexOf(held);
                if (index < 0)
                {
                    return false;
                }

                kept[index] = next;
                return true;
            }
        }

        public Task<bool> IsOffAsync(string trader) => Task.FromResult(false);

        public Task SwitchAsync(string trader, bool isOff) => Task.CompletedTask;

        public Task<AgentSettingsRevision?> ReadAsync(string trader) => Task.FromResult<AgentSettingsRevision?>(null);

        public Task KeepAsync(string trader, AgentSettingsRevision revision) => Task.CompletedTask;
    }

    private static readonly AgentActionRules Rules =
        new(Enum.GetValues<DeskAction>().ToDictionary(action => action, _ => new ActionSetting(ActionAutonomy.Propose)), TimeSpan.FromSeconds(30), 10, TimeSpan.FromSeconds(10));

    private static ProposeAction ProposingOn(Desk desk, TimeProvider time) => new(desk, desk, desk, new TraderPolicies(desk, Rules, time), Rules, time);

    public static async Task ActionsAskedAtOnceOnOneRequestKeepOneProposal()
    {
        var desk = new Desk();
        var proposing = ProposingOn(desk, new FakeTimeProvider());
        using var actions = new ActionsOfATurn();
        Func<Func<Task<ActionAnswer>>, Task<ActionAnswer>> takeInTurn = actions.TakeInTurnAsync;

        await Task.WhenAll(Enumerable.Range(4, 3).Select(ticks => Task.Run(() => takeInTurn(() => proposing.SetHalfSpreadAsync(Ada, Request, ticks, "")))));

        Specification.Assert(desk.Kept.Length == 1, $"{desk.Kept.Length} proposals were kept on one request within its pause.");
    }

    public static async Task ReplicasDecidingAtOnceRunAProposalOnceAtMost()
    {
        var desk = new Desk();
        var time = new FakeTimeProvider();
        var proposing = ProposingOn(desk, time);
        var proposal = (await proposing.PullAsync(Ada, Request, "")).Proposal!;
        DecideProposal Replica() => new(desk, desk, desk, new TraderPolicies(desk, Rules, time), time);

        IEnumerable<Task> decisions =
        [
            Task.Run(() => Replica().ApproveAsync(Ada, proposal.Id)),
            Task.Run(() => Replica().ApproveAsync(Ada, proposal.Id)),
            Task.Run(() => Replica().RejectAsync(Ada.Id, proposal.Id)),
        ];
        await Task.WhenAll(decisions);

        var settled = desk.Kept.Single().Status;
        Specification.Assert(desk.Runs == (settled == ProposalStatus.Rejected ? 0 : 1), $"A proposal settled as {settled} ran {desk.Runs} times.");
        Specification.Assert(settled is ProposalStatus.Rejected or ProposalStatus.Done, $"A decided proposal was left {settled}.");
    }
}
