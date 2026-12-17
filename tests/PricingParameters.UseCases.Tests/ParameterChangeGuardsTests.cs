using Microsoft.Extensions.Time.Testing;
using PricingParameters.Entities;

namespace PricingParameters.UseCases.Tests;

public sealed class ParameterChangeGuardsTests
{
    private static readonly PricingParametersChangePolicy Policy = PricingParametersChangePolicy.Default;
    private static readonly PricingParametersAuthor Alice = PricingParametersAuthor.TraderNamed("alice");
    private readonly InMemoryUnderlyingPricingParameters store = new();
    private readonly SetUnderlyingPricingParameters setParameters;

    public ParameterChangeGuardsTests() =>
        setParameters = new SetUnderlyingPricingParameters(store, store, new FakeTimeProvider(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero)));

    private Task<PricingParametersChangeResult> SetAsync(double volatility, double rate, double dividend, long? expectedVersion, string? reason = null, PricingParametersAuthor? author = null) =>
        setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", volatility, rate, dividend, expectedVersion, new PricingParametersHold(true, false), author ?? Alice, reason), TestContext.Current.CancellationToken);

    [Fact]
    public void A_trader_change_beyond_five_volatility_points_or_one_rate_point_needs_a_reason()
    {
        Policy.RefusalOf((0.55, 0.04, 0), (0.6, 0.05, 0.01), null).ShouldBeNull();
        Policy.RefusalOf((0.55, 0.04, 0), (0.6001, 0.04, 0), null).ShouldBe(PricingParametersRejection.ReasonRequired);
        Policy.RefusalOf((0.55, 0.04, 0), (0.55, 0.0501, 0), " ").ShouldBe(PricingParametersRejection.ReasonRequired);
        Policy.RefusalOf((0.55, 0.04, 0), (0.55, 0.04, 0.0101), null).ShouldBe(PricingParametersRejection.ReasonRequired);
        Policy.RefusalOf((0.55, 0.04, 0), (0.62, 0.04, 0), "fed day").ShouldBeNull();
        Policy.RefusalOf((0.1, 0.03, 0), (0.15, 0.04, 0), null).ShouldBeNull();
    }

    [Fact]
    public void A_trader_change_beyond_twenty_five_volatility_points_or_ten_rate_points_is_refused_even_with_a_reason()
    {
        Policy.RefusalOf((0.55, 0.04, 0), (0.8, 0.04, 0), "squeeze").ShouldBeNull();
        Policy.RefusalOf((0.55, 0.04, 0), (0.8001, 0.04, 0), "squeeze").ShouldBe(PricingParametersRejection.ChangeTooLarge);
        Policy.RefusalOf((0.55, 0.04, 0), (0.55, 0.1401, 0), "squeeze").ShouldBe(PricingParametersRejection.ChangeTooLarge);
        Policy.RefusalOf((0.55, 0.04, 0.2), (0.55, 0.04, 0.0999), "squeeze").ShouldBe(PricingParametersRejection.ChangeTooLarge);
    }

    [Fact]
    public void A_reason_is_at_most_two_hundred_characters()
    {
        Policy.RefusalOf((0.55, 0.04, 0), (0.55, 0.04, 0), new string('x', 200)).ShouldBeNull();
        Policy.RefusalOf((0.55, 0.04, 0), (0.55, 0.04, 0), new string('x', 201)).ShouldBe(PricingParametersRejection.ReasonTooLong);
    }

    [Fact]
    public void Large_means_beyond_the_reason_threshold_on_any_parameter()
    {
        Policy.IsLarge((0.55, 0.04, 0), (0.6, 0.05, 0.01)).ShouldBeFalse();
        Policy.IsLarge((0.55, 0.04, 0), (0.6001, 0.04, 0)).ShouldBeTrue();
        Policy.IsLarge((0.55, 0.04, 0), (0.55, 0.0501, 0)).ShouldBeTrue();
        Policy.IsLarge((0.55, 0.04, 0), (0.55, 0.04, 0.0101)).ShouldBeTrue();
        Policy.ShouldBe(new PricingParametersChangePolicy(5, 25, 1, 10));
    }

    [Fact]
    public async Task A_large_change_without_a_reason_is_refused_and_records_nothing()
    {
        await SetAsync(0.55, 0.04, 0, null);

        var refused = await SetAsync(0.65, 0.04, 0, 1);

        refused.Rejection.ShouldBe(PricingParametersRejection.ReasonRequired);
        store.Revisions.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_reason_of_a_large_change_is_kept_on_its_revision_and_the_change_is_known_as_large()
    {
        await SetAsync(0.55, 0.04, 0, null);

        var changed = await SetAsync(0.65, 0.04, 0, 1, "  vol event after the fed  ");

        var parameters = changed.Parameters.ShouldNotBeNull();
        (parameters.WasLargeChange, parameters.ChangeReason).ShouldBe((true, "vol event after the fed"));
        store.Revisions[^1].Reason.ShouldBe("vol event after the fed");
    }

    [Fact]
    public async Task A_small_change_keeps_no_blank_reason_and_is_not_large()
    {
        await SetAsync(0.55, 0.04, 0, null);

        var changed = await SetAsync(0.56, 0.04, 0, 1, "   ");

        (changed.Parameters!.WasLargeChange, changed.Parameters.ChangeReason).ShouldBe((false, null));
        store.Revisions[^1].Reason.ShouldBeNull();
    }

    [Fact]
    public async Task Calibration_is_never_held_by_the_trader_guards()
    {
        await SetAsync(0.55, 0.04, 0, null);

        var calibrated = await SetAsync(0.95, 0.04, 0, 1, author: PricingParametersAuthor.CalibrationFrom("deribit-dvol"));

        calibrated.Parameters.ShouldNotBeNull().WasLargeChange.ShouldBeFalse();
    }
}
