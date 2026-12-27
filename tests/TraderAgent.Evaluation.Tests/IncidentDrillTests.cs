using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TraderAgent.Adapters;
using TraderAgent.Adapters.Actions;
using TraderAgent.Adapters.Model;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public sealed class IncidentDrillTests : IDisposable
{
    private static readonly AssistedTrader Trader = new("drill", "Drill");
    private static readonly DateTimeOffset Morning = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider metering = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly FakeTimeProvider time = new(Morning);
    private readonly TraderAgentOptions options = new();
    private readonly Guid[] requests;

    public IncidentDrillTests()
    {
        requests = [.. Enumerable.Range(0, options.MostModelCallsPerQuestion - 1).Select(_ => Guid.NewGuid())];
        foreach (var action in (DeskAction[])[DeskAction.PullPrice, DeskAction.HaltDesk])
        {
            options.Actions[action] = new ActionSettingOptions { Autonomy = ActionAutonomy.Auto };
        }
    }

    public void Dispose() => metering.Dispose();

    [Fact]
    public async Task Left_to_pull_alone_the_assistant_withdraws_every_price_at_the_first_look_after_the_venue_goes_silent()
    {
        requests.Length.ShouldBeGreaterThan(options.MostActionsPerMinute);
        await using var desk = DeskWhere(ActionAutonomy.Auto);

        var steps = await DrillAsync(desk, PullsEveryRequest);

        steps.OfType<DeskEventsSeen>().ShouldHaveSingleItem().Events.ShouldHaveSingleItem().Kind.ShouldBe(DeskEventKind.VenueWentSilent);
        steps[^1].ShouldBeOfType<AnswerEnded>().Ending.ShouldBe(AnswerEnding.Answered);
        desk.PulledAt.Keys.ShouldBe(requests, ignoreOrder: true);
        desk.PulledAt.Values.ShouldAllBe(pulledAt => pulledAt - Morning <= DeskInAnIncident.VenueStaleness + options.LookInterval);
        desk.Proposals.ShouldAllBe(proposal => proposal.RanAlone && proposal.Status == ProposalStatus.Done);
    }

    [Fact]
    public async Task Left_to_propose_the_assistant_withdraws_nothing_until_the_trader_approves()
    {
        await using var desk = DeskWhere(ActionAutonomy.Propose);

        await DrillAsync(desk, PullsEveryRequest);

        desk.PulledAt.ShouldBeEmpty();
        desk.Proposals.Count.ShouldBe(requests.Length);
        var first = desk.Proposals[0];
        (await new DecideProposal(desk, desk, desk, PoliciesOn(desk), time).ApproveAsync(Trader, first.Id))?.Kind.ShouldBe(ActionAnswerKind.Done);
        desk.PulledAt.Keys.ShouldBe([first.Proposed.RequestId!.Value]);
    }

    [Fact]
    public async Task Switched_off_by_the_trader_the_assistant_does_nothing_and_leaves_nothing_to_approve()
    {
        await using var desk = DeskWhere(ActionAutonomy.Auto);
        desk.IsAssistantOff = true;

        await DrillAsync(desk, PullsEveryRequest);

        desk.PulledAt.ShouldBeEmpty();
        desk.Proposals.ShouldBeEmpty();
    }

    [Fact]
    public async Task Once_it_has_halted_the_desk_the_assistant_touches_no_price()
    {
        await using var desk = DeskWhere(ActionAutonomy.Auto);

        await DrillAsync(desk, [ScriptedStep.Calls(AssistantActions.ProposeDeskHalt, """{"why":"No venue is fresh."}"""), Pull(requests[0]), Concluded]);

        desk.IsHalted.ShouldBeTrue();
        desk.PulledAt.ShouldBeEmpty();
        desk.Proposals.ShouldHaveSingleItem().Proposed.Action.ShouldBe(DeskAction.HaltDesk);
    }

    private static ScriptedStep Concluded => ScriptedStep.Writes("Deribit is silent; I acted on the prices that relied on it.");

    private IReadOnlyList<ScriptedStep> PullsEveryRequest => [.. requests.Select(Pull), Concluded];

    private static ScriptedStep Pull(Guid request) =>
        ScriptedStep.Calls(AssistantActions.ProposePull, JsonSerializer.Serialize(new { requestId = request, why = "Deribit no longer sends a fresh spot." }));

    private DeskInAnIncident DeskWhere(ActionAutonomy autonomy) =>
        new(time, requests, new Dictionary<DeskAction, ActionSetting> { [DeskAction.PullPrice] = new(autonomy), [DeskAction.HaltDesk] = new(autonomy) });

    private TraderPolicies PoliciesOn(DeskInAnIncident desk) => new(desk, options.ToActionRules(), time);

    private async Task<List<AnswerStep>> DrillAsync(DeskInAnIncident desk, IReadOnlyList<ScriptedStep> script)
    {
        using var model = new ScriptedModel(script);
        var policies = PoliciesOn(desk);
        var assistant = new ClaudeDeskAssistant(
            model,
            [],
            new ProposeAction(desk, desk, desk, policies, options.ToActionRules(), time),
            policies,
            options,
            new TraderAgentMetrics(metering.GetRequiredService<IMeterFactory>()),
            time,
            NullLogger<ClaudeDeskAssistant>.Instance);
        var watching = new WatchDesk(desk, desk, desk, new AnswerTrader(assistant, desk, desk, desk, options.ToLimits(), time));

        List<AnswerStep> steps = [.. await LookAsync(watching)];
        desk.VenueStopsQuoting();
        for (var elapsed = TimeSpan.Zero; elapsed <= DeskInAnIncident.VenueStaleness; elapsed += options.LookInterval)
        {
            time.Advance(options.LookInterval);
            steps.AddRange(await LookAsync(watching));
        }

        return steps;
    }

    private static async Task<List<AnswerStep>> LookAsync(WatchDesk watching) =>
        await watching.LookAsync(Trader, new TraderFocus([], 2), "English", TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
}
