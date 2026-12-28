using Microsoft.Extensions.Time.Testing;
using PricingParameters.Entities;

namespace PricingParameters.UseCases.Tests;

public sealed class TraderPricingDecisionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly NewYear = new(2027, 1, 1);
    private static readonly PricingParametersAuthor Alice = PricingParametersAuthor.TraderNamed("alice");

    private readonly InMemoryUnderlyingPricingParameters store = new();
    private readonly SetUnderlyingPricingParameters setParameters;
    private readonly HoldExpiryPricingParameters holdExpiry;

    public TraderPricingDecisionTests()
    {
        var clock = new FakeTimeProvider(Now);
        setParameters = new SetUnderlyingPricingParameters(store, store, clock);
        holdExpiry = new HoldExpiryPricingParameters(store, store, clock);
    }

    private Task<PricingParametersChangeResult> SetAsync(double volatility, long? expectedVersion, PricingParametersHold hold, PricingParametersAuthor author, string? reason = null) =>
        setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("btc", volatility, 0.04, 0.01, expectedVersion, hold, author, reason), TestContext.Current.CancellationToken);

    private Task<PricingParametersChangeResult> HoldAsync(double? volatility, double? rate, double? dividend, long expectedVersion, string? reason = null) =>
        holdExpiry.ExecuteAsync(new HoldExpiryPricingParametersCommand("btc", NewYear, volatility, rate, dividend, expectedVersion, Alice, reason), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Forced_parameters_are_told_with_what_they_replace_their_author_and_their_reason()
    {
        await SetAsync(0.55, null, PricingParametersHold.None, Alice);
        await SetAsync(0.65, 1, new PricingParametersHold(ForcesVolatility: true, ForcesCarry: false), Alice, "macro event");
        await SetAsync(0.65, 2, new PricingParametersHold(ForcesVolatility: false, ForcesCarry: true), Alice);

        store.Decisions.ShouldBe(
        [
            new TraderPricingDecision(TraderPricingDecision.ParametersChanged, "BTC", null, "", "volatility 0.55; rate 0.04; dividend 0.01", "alice", Now, null),
            new TraderPricingDecision(TraderPricingDecision.ParametersChanged, "BTC", null, "volatility 0.55; rate 0.04; dividend 0.01", "volatility 0.65 forced; rate 0.04; dividend 0.01", "alice", Now, "macro event"),
            new TraderPricingDecision(TraderPricingDecision.ParametersChanged, "BTC", null, "volatility 0.65 forced; rate 0.04; dividend 0.01", "volatility 0.65; rate 0.04; dividend 0.01 forced", "alice", Now, null),
        ]);
    }

    [Fact]
    public async Task An_expiry_held_then_released_is_told_against_what_it_held_before()
    {
        await SetAsync(0.55, null, PricingParametersHold.None, Alice);
        store.Decisions.Clear();

        await HoldAsync(0.65, null, null, 1, "expiry pinned");
        await HoldAsync(null, 0.045, 0, 2, "carry of the desk");
        await HoldAsync(null, null, null, 3);

        store.Decisions.Select(decision => (decision.Kind, decision.ExpiryDate, decision.Before, decision.After, decision.DecidedBy, decision.Reason)).ShouldBe(
        [
            (TraderPricingDecision.ExpiryHeld, NewYear, TraderPricingDecision.NothingHeld, "volatility 0.65", "alice", "expiry pinned"),
            (TraderPricingDecision.ExpiryHeld, NewYear, "volatility 0.65", "rate 0.045; dividend 0", "alice", "carry of the desk"),
            (TraderPricingDecision.ExpiryReleased, NewYear, "rate 0.045; dividend 0", TraderPricingDecision.NothingHeld, "alice", null),
        ]);
    }

    [Fact]
    public async Task A_calibration_is_no_decision_of_the_desk()
    {
        await SetAsync(0.55, null, PricingParametersHold.None, PricingParametersAuthor.CalibrationFrom("DVOL"));

        store.PublishedChanges.Count.ShouldBe(1);
        store.Decisions.ShouldBeEmpty();
        TraderPricingDecision.OfExpiry(NewYear, null, null, store.Revisions[0]).ShouldBeNull();
    }

    [Fact]
    public async Task A_refused_change_is_told_to_nobody()
    {
        await SetAsync(0.55, null, PricingParametersHold.None, Alice);
        store.Decisions.Clear();

        await SetAsync(0.6, 7, PricingParametersHold.None, Alice);
        await HoldAsync(0.65, null, null, 7, "stale");

        store.Decisions.ShouldBeEmpty();
    }
}
