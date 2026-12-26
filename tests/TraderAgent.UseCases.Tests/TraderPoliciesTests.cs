using Microsoft.Extensions.Time.Testing;
using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class TraderPoliciesTests
{
    private static readonly AssistedTrader Alice = new("sub-alice", "alice");

    private readonly DeskInMemory desk = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero));

    private TraderPolicies Policies => new(
        desk,
        new AgentActionRules(
            new Dictionary<DeskAction, ActionSetting> { [DeskAction.PullPrice] = new(ActionAutonomy.Auto), [DeskAction.WidenSpread] = new(ActionAutonomy.Bounded, 2) },
            TimeSpan.FromSeconds(30),
            10,
            TimeSpan.FromSeconds(10)),
        time);

    [Fact]
    public async Task What_the_trader_chooses_is_kept_with_its_author_and_time_and_applies_to_that_trader_only()
    {
        var chosen = new Dictionary<DeskAction, ActionSetting> { [DeskAction.PullPrice] = new(ActionAutonomy.Auto), [DeskAction.WidenSpread] = new(ActionAutonomy.Bounded, 2) };

        (await Policies.ChooseAsync(Alice, chosen)).ShouldBeEmpty();

        desk.Chosen["sub-alice"].ShouldBe(new AgentSettingsRevision(time.GetUtcNow(), "alice", chosen));
        (await Policies.OfAsync("sub-alice")).SettingOf(DeskAction.PullPrice).ShouldBe(new ActionSetting(ActionAutonomy.Auto));
        (await Policies.OfAsync("sub-bob")).SettingOf(DeskAction.PullPrice).ShouldBe(new ActionSetting(ActionAutonomy.Propose));
    }

    [Theory]
    [InlineData(DeskAction.WidenSpread, ActionAutonomy.Auto, 0)]
    [InlineData(DeskAction.WidenSpread, ActionAutonomy.Bounded, 3)]
    [InlineData(DeskAction.WidenSpread, ActionAutonomy.Bounded, -1)]
    [InlineData(DeskAction.HaltDesk, ActionAutonomy.Propose, 0)]
    public async Task A_choice_beyond_the_desk_is_refused_and_nothing_is_kept(DeskAction action, ActionAutonomy autonomy, int bound)
    {
        var refused = await Policies.ChooseAsync(Alice, new Dictionary<DeskAction, ActionSetting> { [DeskAction.PullPrice] = new(ActionAutonomy.Off), [action] = new(autonomy, bound) });

        refused.ShouldBe([action]);
        desk.Chosen.ShouldBeEmpty();
    }
}
