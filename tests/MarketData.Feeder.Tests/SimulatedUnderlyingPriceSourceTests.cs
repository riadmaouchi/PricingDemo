using MarketData.Adapters.Sources;
using MarketData.Entities;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Feeder.Tests;

public sealed class SimulatedUnderlyingPriceSourceTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    private static async Task<List<UnderlyingPriceQuote>> QuotesOfAsync(DateTimeOffset start, int rounds)
    {
        var clock = new FakeTimeProvider(start);
        var source = new SimulatedUnderlyingPriceSource(Options.Create(new SimulatedPriceSourceOptions()), clock);
        var cancellation = TestContext.Current.CancellationToken;
        await using var quotes = source.StreamQuotesAsync(cancellation).GetAsyncEnumerator(cancellation);
        var received = new List<UnderlyingPriceQuote>();
        for (var round = 0; round < rounds; round++)
        {
            var next = quotes.MoveNextAsync();
            clock.Advance(Interval);
            (await next).ShouldBeTrue();
            received.Add(quotes.Current);
            (await quotes.MoveNextAsync()).ShouldBeTrue();
            received.Add(quotes.Current);
        }

        return received;
    }

    [Fact]
    public async Task Two_feeders_started_apart_publish_the_same_quote_for_the_same_instant()
    {
        var first = await QuotesOfAsync(Morning.AddMilliseconds(3), 40);
        var second = await QuotesOfAsync(Morning.AddMilliseconds(1_027), 40);

        var shared = first.Join(second, quote => (quote.UnderlyingSymbol, quote.QuotedAt), quote => (quote.UnderlyingSymbol, quote.QuotedAt), (mine, theirs) => (mine, theirs)).ToList();
        shared.Count.ShouldBe(40);
        shared.ShouldAllBe(pair => pair.mine == pair.theirs);
        first.ShouldAllBe(quote => quote.QuotedAt.Ticks % Interval.Ticks == 0 && quote.Source == "simulation");
        first.Take(2).Select(quote => (quote.UnderlyingSymbol, quote.QuotedAt)).ShouldBe([("BTC", Morning.AddMilliseconds(50)), ("ETH", Morning.AddMilliseconds(50))]);
        first.Select(quote => quote.QuotedAt).Distinct().Count().ShouldBe(40);
    }

    [Fact]
    public async Task An_index_is_quoted_from_the_open_of_its_exchange()
    {
        var open = new DateTimeOffset(2026, 12, 22, 14, 30, 0, TimeSpan.Zero);

        (await QuotesOfAsync(open.AddSeconds(-30), 40)).ShouldNotContain(quote => quote.UnderlyingSymbol == "SPX");
        (await QuotesOfAsync(open, 2)).ShouldContain(quote => quote.UnderlyingSymbol == "SPX" && quote.QuotedAt == open + Interval);
    }

    [Fact]
    public void Each_simulated_underlying_follows_its_own_path_on_the_quote_interval()
    {
        var options = new SimulatedPriceSourceOptions { RandomSeed = 7, QuoteInterval = TimeSpan.FromMilliseconds(100) };
        var bitcoin = options.SpotPathOf(options.EffectiveUnderlyings[0]);

        bitcoin.ShouldBe(new SimulatedSpotPath(60_000, 0.55, SimulatedSpotPath.SeedOf(7, "BTC"), TimeSpan.FromMilliseconds(100)));
        options.SpotPathOf(options.EffectiveUnderlyings[1]).Seed.ShouldNotBe(bitcoin.Seed);
    }
}
