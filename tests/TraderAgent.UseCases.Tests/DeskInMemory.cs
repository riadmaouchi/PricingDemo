using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

internal sealed class DeskInMemory : IDeskControls, IActionProposals, IAgentSwitch, IAgentSettings
{
    public static readonly Guid Request = Guid.Parse("0199a000-0000-7000-8000-000000000007");

    private readonly Dictionary<(string Trader, Guid Id), ActionProposal> proposals = [];

    public ControlledRequest Situation { get; set; } = new(12, IsPricedAutomatically: true, HalfSpreadInTicks: 3, VolatilityShiftInPoints: 0.5, CanBePulled: true, CanBeResumed: false, CanBePriced: true);

    public HeldMarks Marks { get; set; } = new(4, 0.5m, -1);

    public bool IsHalted { get; set; }

    public bool Refuses { get; set; }

    public bool AnotherReplicaDecidesFirst { get; set; }

    public Dictionary<string, AgentSettingsRevision> Chosen { get; } = [];

    public HashSet<string> SwitchedOff { get; } = [];

    public List<(ProposedAction Action, string Author)> Ran { get; } = [];

    public Task<ControlledRequest?> DescribeRequestAsync(Guid requestId) => Task.FromResult(requestId == Request ? Situation : null);

    public Task<HeldMarks?> DescribeMarksAsync(string underlyingSymbol, DateOnly expiryDate) => Task.FromResult(underlyingSymbol == "BTC" ? Marks : null);

    public Task<bool> IsDeskHaltedAsync() => Task.FromResult(IsHalted);

    public Task<bool> RunAsync(ProposedAction action, string decidedBy)
    {
        Ran.Add((action, decidedBy));
        return Task.FromResult(!Refuses);
    }

    public Task KeepAsync(ActionProposal proposal)
    {
        proposals[(proposal.Trader, proposal.Id)] = proposal;
        return Task.CompletedTask;
    }

    public Task<ActionProposal?> ReadAsync(string trader, Guid id) => Task.FromResult(proposals.GetValueOrDefault((trader, id)));

    public Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader) =>
        Task.FromResult<IReadOnlyList<ActionProposal>>([.. proposals.Values.Where(proposal => proposal.Trader == trader)]);

    public Task<bool> ReplaceAsync(ActionProposal held, ActionProposal next)
    {
        var key = (held.Trader, held.Id);
        if (AnotherReplicaDecidesFirst)
        {
            proposals[key] = held with { Status = ProposalStatus.Rejected };
        }

        if (proposals[key] != held)
        {
            return Task.FromResult(false);
        }

        proposals[key] = next;
        return Task.FromResult(true);
    }

    public Task<AgentSettingsRevision?> ReadAsync(string trader) => Task.FromResult(Chosen.GetValueOrDefault(trader));

    public Task KeepAsync(string trader, AgentSettingsRevision revision)
    {
        Chosen[trader] = revision;
        return Task.CompletedTask;
    }

    public Task<bool> IsOffAsync(string trader) => Task.FromResult(SwitchedOff.Contains(trader));

    public Task SwitchAsync(string trader, bool isOff)
    {
        _ = isOff ? SwitchedOff.Add(trader) : SwitchedOff.Remove(trader);
        return Task.CompletedTask;
    }
}
