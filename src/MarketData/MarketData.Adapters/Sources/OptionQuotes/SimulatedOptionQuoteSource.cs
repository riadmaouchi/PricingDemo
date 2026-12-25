using System.Runtime.CompilerServices;
using Instruments.Contracts.Products;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed class SimulatedOptionUnderlying
{
    public string Symbol { get; set; } = string.Empty;

    public decimal ReferencePrice { get; set; }

    public decimal StrikeStep { get; set; }
}

public sealed class SimulatedOptionQuoteOptions
{
    public const string SectionName = "MarketData:SimulatedOptions";

    public static readonly SimulatedOptionUnderlying[] DefaultUnderlyings =
    [
        new() { Symbol = "BTC", ReferencePrice = 60_000m, StrikeStep = 1_000m },
        new() { Symbol = "ETH", ReferencePrice = 3_000m, StrikeStep = 50m },
        new() { Symbol = "SPX", ReferencePrice = 6_800m, StrikeStep = 100m },
    ];

    public TimeSpan QuoteInterval { get; set; } = TimeSpan.FromSeconds(1);

    public int WeeklyExpiries { get; set; } = 4;

    public int MonthlyExpiries { get; set; } = 2;

    public decimal LowestStrikeShare { get; set; } = 0.5m;

    public decimal HighestStrikeShare { get; set; } = 1.5m;

    public SimulatedOptionUnderlying[] Underlyings { get; set; } = [];

    public IReadOnlyList<SimulatedOptionUnderlying> EffectiveUnderlyings => Underlyings.Length > 0 ? Underlyings : DefaultUnderlyings;
}

public sealed class SimulatedOptionQuoteSource(
    IOptions<SimulatedPriceSourceOptions> spots,
    IOptions<SimulatedOptionQuoteOptions> options,
    TimeProvider timeProvider) : IOptionQuoteSource
{
    private static readonly QuotedOptionRight[] Rights = [QuotedOptionRight.Call, QuotedOptionRight.Put];

    public string Venue => SimulatedOptionMarket.Venue;

    public async IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var market = options.Value;
        var simulation = spots.Value;
        var quoted = market.EffectiveUnderlyings
            .Select(underlying => (Listing: underlying, Spot: simulation.EffectiveUnderlyings.FirstOrDefault(spot => spot.Symbol == underlying.Symbol)))
            .Where(pair => pair.Spot is not null)
            .Select(pair => new QuotedUnderlying(pair.Listing, pair.Spot!, simulation.SpotPathOf(pair.Spot!), OptionProducts.Of(pair.Listing.Symbol)))
            .ToList();
        using var timer = new PeriodicTimer(market.QuoteInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var now = timeProvider.GetUtcNow();
            var quotedAt = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % market.QuoteInterval.Ticks), TimeSpan.Zero);
            var expiries = SimulatedOptionMarket.ExpiriesAfter(DateOnly.FromDateTime(quotedAt.UtcDateTime), market.WeeklyExpiries, market.MonthlyExpiries);
            foreach (var underlying in quoted.Where(underlying => underlying.Product.IsOpenAt(quotedAt)))
            {
                foreach (var update in UpdatesOf(underlying, underlying.Path.PriceAt(quotedAt), expiries, market, quotedAt))
                {
                    yield return update;
                }
            }
        }
    }

    private static IEnumerable<OptionQuoteUpdate> UpdatesOf(QuotedUnderlying underlying, double spot, IReadOnlyList<DateOnly> expiries, SimulatedOptionQuoteOptions market, DateTimeOffset now)
    {
        var strikes = SimulatedOptionMarket.StrikesAround(underlying.Listing.ReferencePrice, underlying.Listing.StrikeStep, market.LowestStrikeShare, market.HighestStrikeShare);
        foreach (var expiry in expiries.Select(underlying.Product.LastTradingDayUpTo).Distinct())
        {
            var years = SimulatedOptionMarket.YearsToExpiry(underlying.Product.ExpiresAt(expiry), now);
            if (years <= 0)
            {
                continue;
            }

            foreach (var strike in strikes)
            {
                foreach (var right in Rights)
                {
                    var symbol = SimulatedOptionMarket.VenueSymbolOf(underlying.Listing.Symbol, expiry, strike, right);
                    var quote = SimulatedOptionMarket.QuoteOf(symbol, strike, right, spot, years, underlying.Spot.AnnualVolatility, now);
                    yield return new OptionQuoteUpdate(underlying.Listing.Symbol, expiry, SimulatedOptionMarket.Venue, now, quote);
                }
            }
        }
    }

    private sealed record QuotedUnderlying(SimulatedOptionUnderlying Listing, SimulatedUnderlying Spot, SimulatedSpotPath Path, OptionProduct Product);
}
