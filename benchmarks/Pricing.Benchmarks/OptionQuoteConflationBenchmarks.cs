using BenchmarkDotNet.Attributes;
using MarketData.Entities;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
[InvocationCount(PublicationIntervals)]
public class OptionQuoteConflationBenchmarks
{
    private const int PublicationIntervals = 16;
    private const int Chains = 120;
    private const int OptionsPerChain = 100;
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 15, 0, 0, TimeSpan.Zero);
    private static readonly string[] Venues = ["deribit", "binance", "bybit", "okx"];

    private OptionQuoteUpdate[][] tickersByInterval = [];
    private OptionQuoteBook book = null!;
    private int interval;

    [Params(0, 10)]
    public int PercentOfChainsThatMove { get; set; }

    [GlobalSetup]
    public void StampEveryIntervalOfTheVenueTickers()
    {
        var movingEvery = PercentOfChainsThatMove == 0 ? int.MaxValue : 100 / PercentOfChainsThatMove;
        tickersByInterval =
        [
            .. Enumerable.Range(0, PublicationIntervals + 1).Select(cycle => Enumerable.Range(0, Chains).SelectMany(chain => Enumerable.Range(0, OptionsPerChain).Select(option =>
            {
                var quotedAt = Start.AddMilliseconds(250 * cycle);
                var bid = 100m + option + (chain % movingEvery == 0 && option == 0 ? cycle : 0);
                return new OptionQuoteUpdate(
                    "BTC",
                    new DateOnly(2026, 12, 4).AddDays(7 * (chain / Venues.Length)),
                    Venues[chain % Venues.Length],
                    quotedAt,
                    new ListedOptionQuote($"BTC-{chain}-{option}", 40_000m + (option * 1_000m), option % 2 == 0 ? QuotedOptionRight.Call : QuotedOptionRight.Put, bid, bid + 5m, bid + 2.5m, 0.5, 1m, 1m, quotedAt));
            })).ToArray()),
        ];
    }

    [IterationSetup]
    public void KnowEveryQuoteAlready()
    {
        book = new OptionQuoteBook();
        foreach (var ticker in tickersByInterval[0])
        {
            book.Record(ticker);
        }

        book.TakeChangedChains();
        interval = 0;
    }

    [Benchmark(Description = "Venue tickers of one publication interval, then the quotes to publish")]
    public int RecordTickersThenTakeChangedChains()
    {
        foreach (var ticker in tickersByInterval[++interval])
        {
            book.Record(ticker);
        }

        var published = 0;
        foreach (var chain in book.TakeChangedChains())
        {
            published += chain.Quotes.Count;
        }

        return published;
    }
}
