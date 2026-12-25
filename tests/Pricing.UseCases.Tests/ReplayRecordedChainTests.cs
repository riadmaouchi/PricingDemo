using Pricing.Entities;

namespace Pricing.UseCases.Tests;

public sealed class ReplayRecordedChainTests
{
    private static readonly DateTimeOffset Asked = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly OptionChainKey ChristmasChain = new("BTC", new DateOnly(2026, 12, 25));
    private static readonly UnderlyingPricingParameters Calibrated = new(0.55, 0.04, 0, Version: 3);
    private static readonly OptionChain Chain = new(ChristmasChain, [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000)], OptionChain.DefaultExpiryCutoff);

    private static readonly ReplayCadence Cadence = new(
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromMinutes(2));

    private sealed class PastDesk(OptionChain? chain, UnderlyingPricingParameters? parameters) : IPastOptionChainCatalog, IUnderlyingPricingParametersCatalog, IRecordedChainMarkets
    {
        public DateTimeOffset? ListedAt { get; private set; }

        public (DateTimeOffset From, DateTimeOffset Before)? Read { get; private set; }

        public Task<OptionChain?> FindChainListedAtAsync(OptionChainKey chainKey, DateTimeOffset listedAt, CancellationToken cancellationToken)
        {
            ListedAt = listedAt;
            return Task.FromResult(chain);
        }

        public Task<UnderlyingPricingParameters?> FindCurrentAsync(string underlyingSymbol, CancellationToken cancellationToken) => Task.FromResult(parameters);

        public Task<RecordedChainMarket> ReadAsync(OptionChainKey chainKey, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
        {
            Read = (from, before);
            VenueSpotQuote[] spot = [.. Enumerable.Range(0, (int)(before - from).TotalSeconds).SelectMany(second => new[] { "coinbase", "kraken" }.Select(venue => new VenueSpotQuote(venue, 60_000 + second, from.AddSeconds(second))))];
            return Task.FromResult(new RecordedChainMarket(spot, [], []));
        }
    }

    private static Task<IEnumerable<OptionChainPricingSheet>?> Replayed(PastDesk past, TimeSpan period) =>
        new ReplayRecordedChain(past, past, past, Cadence).ExecuteAsync(ChristmasChain, Asked, Asked + period, TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_market_is_warmed_up_before_the_period_and_only_the_period_is_returned()
    {
        var past = new PastDesk(Chain, Calibrated);

        var valuedAt = (await Replayed(past, TimeSpan.FromSeconds(10))).ShouldNotBeNull().Select(sheet => (sheet.LatestTheoreticalValues!.ValuedAt, sheet.LatestSpot!.Value.Price)).ToList();

        past.Read.ShouldBe((Asked - Cadence.VenueOptionQuoteStaleness, Asked.AddSeconds(10)));
        past.ListedAt.ShouldBe(Asked);
        valuedAt[0].ShouldBe((Asked, 60_120));
        valuedAt.Count.ShouldBe(10);
        valuedAt[^1].ValuedAt.ShouldBeLessThan(Asked.AddSeconds(10));
    }

    [Fact]
    public async Task A_chain_never_listed_or_never_calibrated_cannot_be_replayed()
    {
        (await Replayed(new PastDesk(null, Calibrated), TimeSpan.FromSeconds(1))).ShouldBeNull();
        (await Replayed(new PastDesk(Chain, null), TimeSpan.FromSeconds(1))).ShouldBeNull();
    }

    [Fact]
    public async Task A_replay_lasts_at_most_an_hour_and_never_ends_before_it_starts()
    {
        var past = new PastDesk(Chain, Calibrated);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => Replayed(past, TimeSpan.Zero));
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => Replayed(past, ReplayRecordedChain.LongestPeriod + TimeSpan.FromTicks(1)));
        (await Replayed(past, ReplayRecordedChain.LongestPeriod)).ShouldNotBeNull();
    }
}
