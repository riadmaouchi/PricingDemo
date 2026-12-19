using Microsoft.Extensions.Time.Testing;
using PricingParameters.Entities;

namespace PricingParameters.UseCases.Tests;

public sealed class HoldExpiryPricingParametersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly NewYear = new(2027, 1, 1);
    private static readonly PricingParametersAuthor Alice = PricingParametersAuthor.TraderNamed("alice");
    private readonly InMemoryUnderlyingPricingParameters store = new();
    private readonly HoldExpiryPricingParameters holdExpiry;

    public HoldExpiryPricingParametersTests()
    {
        holdExpiry = new HoldExpiryPricingParameters(store, store, new FakeTimeProvider(Now));
        store.Add(UnderlyingPricingParameters.Define("BTC", 0.55, 0.04, 0, Now.AddDays(-1)).Parameters!);
    }

    private Task<PricingParametersChangeResult> HoldAsync(DateOnly expiry, double? volatility, double? rate, double? dividend, long expectedVersion, string? reason = null) =>
        holdExpiry.ExecuteAsync(new HoldExpiryPricingParametersCommand("btc", expiry, volatility, rate, dividend, expectedVersion, Alice, reason), TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_trader_forces_the_volatility_of_one_expiry_which_is_recorded_and_published()
    {
        var result = await HoldAsync(Christmas, 0.6, null, null, 1);

        var held = result.Parameters.ShouldNotBeNull();
        held.ExpiryHolds.ShouldBe([new ExpiryPricingHold(Christmas, 0.6, null, null)]);
        (held.Version, held.Volatility, held.ForcesVolatility, held.ChangedBy).ShouldBe((2, 0.55, false, "alice"));
        store.Revisions.ShouldHaveSingleItem().Version.ShouldBe(2);
        store.PublishedChanges.ShouldBe([("BTC", 2)]);
    }

    [Fact]
    public async Task A_new_hold_of_an_expiry_replaces_the_previous_one_and_keeps_the_others()
    {
        await HoldAsync(Christmas, 0.6, null, null, 1);
        await HoldAsync(NewYear, null, 0.05, 0.01, 2);

        var result = await HoldAsync(Christmas, 0.62, 0.045, 0, 3);

        result.Parameters!.ExpiryHolds.ShouldBe([new ExpiryPricingHold(NewYear, null, 0.05, 0.01), new ExpiryPricingHold(Christmas, 0.62, 0.045, 0)]);
        result.Parameters.HoldOf(Christmas)!.ForcesCarry.ShouldBeTrue();
    }

    [Fact]
    public async Task Sending_nothing_releases_the_expiry_back_to_the_underlying()
    {
        await HoldAsync(Christmas, 0.6, null, null, 1);

        var result = await HoldAsync(Christmas, null, null, null, 2);

        (result.Parameters!.ExpiryHolds.Count, result.Parameters.Version).ShouldBe((0, 3));
        store.PublishedChanges.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_hold_is_refused_on_a_stale_version_an_unknown_underlying_a_half_carry_or_out_of_range()
    {
        (await HoldAsync(Christmas, 0.6, null, null, 7)).Rejection.ShouldBe(PricingParametersRejection.VersionConflict);
        (await holdExpiry.ExecuteAsync(new HoldExpiryPricingParametersCommand("ETH", Christmas, 0.6, null, null, 1), TestContext.Current.CancellationToken)).Rejection.ShouldBe(PricingParametersRejection.VersionConflict);
        (await HoldAsync(Christmas, null, 0.05, null, 1)).Rejection.ShouldBe(PricingParametersRejection.ExpiryHoldIncomplete);
        (await HoldAsync(Christmas, 9, null, null, 1)).Rejection.ShouldBe(PricingParametersRejection.VolatilityOutOfRange);
        store.PublishedChanges.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_trader_hold_far_from_the_underlying_needs_a_reason_and_beyond_the_policy_is_refused()
    {
        (await HoldAsync(Christmas, 0.62, null, null, 1)).Rejection.ShouldBe(PricingParametersRejection.ReasonRequired);
        (await HoldAsync(Christmas, 0.9, null, null, 1, "squeeze")).Rejection.ShouldBe(PricingParametersRejection.ChangeTooLarge);

        var result = await HoldAsync(Christmas, 0.62, null, null, 1, "christmas event");

        (result.Parameters!.WasLargeChange, result.Parameters.ChangeReason).ShouldBe((true, "christmas event"));
    }

    [Fact]
    public async Task A_concurrent_change_is_reported_as_a_version_conflict()
    {
        store.RejectNextCommitAsConcurrentChange = true;

        (await HoldAsync(Christmas, 0.6, null, null, 1)).Rejection.ShouldBe(PricingParametersRejection.VersionConflict);
    }

    [Fact]
    public void Holds_of_past_expiries_are_forgotten_at_the_next_hold_and_a_revision_keeps_the_holds()
    {
        var parameters = UnderlyingPricingParameters.Define("BTC", 0.55, 0.04, 0, Now).Parameters!;
        parameters.HoldExpiry(new ExpiryPricingHold(new DateOnly(2026, 12, 20), 0.6, null, null), 1, Now);
        parameters.HoldExpiry(new ExpiryPricingHold(Christmas, 0.6, null, null), 2, Now.AddDays(2));

        parameters.ExpiryHolds.ShouldBe([new ExpiryPricingHold(Christmas, 0.6, null, null)]);
        parameters.Revise(0.5, 0.04, 0, 3, Now.AddDays(2)).Parameters!.ExpiryHolds.Count.ShouldBe(1);
        parameters.ReleaseExpiry(Christmas, 99, Now).Rejection.ShouldBe(PricingParametersRejection.VersionConflict);
        new ExpiryPricingHold(Christmas, null, 0.05, 0.01).Over(0.55, 0.04, 0).ShouldBe((0.55, 0.05, 0.01));
    }
}
