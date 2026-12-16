using Microsoft.Extensions.Time.Testing;
using PricingParameters.Entities;

namespace PricingParameters.UseCases.Tests;

public sealed class SetUnderlyingPricingParametersTests
{
    private readonly InMemoryUnderlyingPricingParameters store = new();
    private readonly SetUnderlyingPricingParameters setParameters;

    public SetUnderlyingPricingParametersTests() =>
        setParameters = new SetUnderlyingPricingParameters(store, store, new FakeTimeProvider(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero)));

    [Fact]
    public async Task Defining_parameters_of_a_new_underlying_starts_at_version_one()
    {
        var result = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand(" btc ", 0.55, 0.04, 0, null), TestContext.Current.CancellationToken);

        var parameters = result.Parameters.ShouldNotBeNull();
        parameters.UnderlyingSymbol.ShouldBe("BTC");
        parameters.Version.ShouldBe(1);
        store.PublishedChanges.ShouldBe([("BTC", 1L)]);
        store.CommitCount.ShouldBe(1);
    }

    [Fact]
    public async Task Revising_with_the_expected_version_increments_the_version()
    {
        await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", 0.55, 0.04, 0, null), TestContext.Current.CancellationToken);

        var revision = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", 0.6, 0.045, 0.01, 1), TestContext.Current.CancellationToken);

        var parameters = revision.Parameters.ShouldNotBeNull();
        parameters.Version.ShouldBe(2);
        parameters.Volatility.ShouldBe(0.6);
        store.PublishedChanges.ShouldBe([("BTC", 1L), ("BTC", 2L)]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(5L)]
    public async Task Revising_with_a_stale_or_missing_expected_version_is_a_conflict(long? expectedVersion)
    {
        await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", 0.55, 0.04, 0, null), TestContext.Current.CancellationToken);

        var revision = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", 0.6, 0.04, 0, expectedVersion), TestContext.Current.CancellationToken);

        revision.Rejection.ShouldBe(PricingParametersRejection.VersionConflict);
        store.PublishedChanges.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Commit_rejected_because_another_trader_changed_the_parameters_is_a_conflict()
    {
        store.RejectNextCommitAsConcurrentChange = true;

        var result = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", 0.55, 0.04, 0, null), TestContext.Current.CancellationToken);

        result.Rejection.ShouldBe(PricingParametersRejection.VersionConflict);
        store.CommitCount.ShouldBe(0);
    }

    [Fact]
    public async Task Revising_an_unknown_underlying_is_a_conflict()
    {
        var revision = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("SOL", 0.6, 0.04, 0, 1), TestContext.Current.CancellationToken);

        revision.Rejection.ShouldBe(PricingParametersRejection.VersionConflict);
    }

    [Theory]
    [InlineData(0.0, 0.04, 0.0, PricingParametersRejection.VolatilityOutOfRange)]
    [InlineData(5.01, 0.04, 0.0, PricingParametersRejection.VolatilityOutOfRange)]
    [InlineData(double.NaN, 0.04, 0.0, PricingParametersRejection.VolatilityOutOfRange)]
    [InlineData(0.5, -0.11, 0.0, PricingParametersRejection.RiskFreeRateOutOfRange)]
    [InlineData(0.5, 1.01, 0.0, PricingParametersRejection.RiskFreeRateOutOfRange)]
    [InlineData(0.5, 0.04, 1.5, PricingParametersRejection.DividendYieldOutOfRange)]
    [InlineData(0.5, 0.04, double.PositiveInfinity, PricingParametersRejection.DividendYieldOutOfRange)]
    public async Task Parameters_outside_market_ranges_are_rejected(double volatility, double riskFreeRate, double dividendYield, PricingParametersRejection expected)
    {
        var result = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", volatility, riskFreeRate, dividendYield, null), TestContext.Current.CancellationToken);

        result.Rejection.ShouldBe(expected);
        store.CommitCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(UnderlyingPricingParameters.MinimumVolatility, UnderlyingPricingParameters.MinimumRate)]
    [InlineData(UnderlyingPricingParameters.MaximumVolatility, UnderlyingPricingParameters.MaximumRate)]
    public async Task Parameters_on_the_range_boundaries_are_accepted(double volatility, double rate)
    {
        var result = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", volatility, rate, rate, null), TestContext.Current.CancellationToken);

        result.Parameters.ShouldNotBeNull();
    }

    [Fact]
    public async Task Missing_underlying_symbol_is_rejected()
    {
        var result = await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("  ", 0.5, 0.04, 0, null), TestContext.Current.CancellationToken);

        result.Rejection.ShouldBe(PricingParametersRejection.UnderlyingSymbolMissing);
    }

    [Fact]
    public async Task Every_change_is_kept_as_a_revision_with_its_author_and_what_it_forces()
    {
        var history = new InMemoryUnderlyingPricingParameters();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
        var setClockedParameters = new SetUnderlyingPricingParameters(history, history, clock);
        await setClockedParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("btc", 0.5, 0.04, 0, null), TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(5));

        await setClockedParameters.ExecuteAsync(
            new SetUnderlyingPricingParametersCommand("BTC", 0.55, 0.04, 0, 1, new PricingParametersHold(true, false), PricingParametersAuthor.TraderNamed(" alice ")),
            TestContext.Current.CancellationToken);

        var revisions = await new BrowseUnderlyingPricingParameters(history).ListRevisionsAsync("btc", 10, TestContext.Current.CancellationToken);
        revisions.Select(revision => revision.Version).ShouldBe([2L, 1L]);
        revisions[0].ShouldBe(new PricingParametersRevision("BTC", 2, 0.55, 0.04, 0, true, false, PricingParametersOrigin.Trader, "alice", clock.GetUtcNow(), null));
        revisions[1].ChangedBy.ShouldBe(PricingParametersAuthor.Unattributed.Name);
        (await new BrowseUnderlyingPricingParameters(history).ListRevisionsAsync("BTC", 1, TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Version.ShouldBe(2);
    }

    [Fact]
    public async Task A_rejected_change_leaves_no_revision()
    {
        await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("BTC", 9, 0.04, 0, null), TestContext.Current.CancellationToken);

        store.Revisions.ShouldBeEmpty();
    }
}
