using BenchmarkDotNet.Attributes;
using Pricing.Entities;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class CompositeSpotBenchmarks
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] Venues = ["deribit", "binance", "bybit", "okx", "coinbase", "kraken", "bitstamp"];

    private CompositeSpot spot = null!;
    private long tick;

    [GlobalSetup]
    public void RecordVenueQuotes()
    {
        spot = new CompositeSpot(TimeSpan.FromSeconds(10));
        for (var venue = 0; venue < Venues.Length; venue++)
        {
            spot.Record(new VenueSpotQuote(Venues[venue], 60_000 + venue, Now));
        }
    }

    [Benchmark]
    public SpotQuote? ComputeCompositeSpot() => spot.IndexAt(Now);

    [Benchmark]
    public bool RecordVenueQuote() => spot.Record(new VenueSpotQuote("binance", 60_001, Now.AddTicks(++tick)));

    [Benchmark]
    public bool IgnoreTheSameTickFromTheOtherFeeder() => spot.Record(new VenueSpotQuote("binance", 60_000, Now));
}
