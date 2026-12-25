using System.Globalization;
using System.Runtime.CompilerServices;
using Instruments.Contracts.Products;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.Extensions.Options;

namespace Instruments.Adapters.Catalogs;

public sealed class SimulatedUnderlyingListing
{
    public string Symbol { get; set; } = string.Empty;

    public decimal ReferencePrice { get; set; }

    public decimal StrikeStep { get; set; }
}

public sealed class SimulatedOptionCatalogOptions
{
    public const string SectionName = "Catalogs:Simulated";

    public static readonly SimulatedUnderlyingListing[] DefaultUnderlyings =
    [
        new() { Symbol = "BTC", ReferencePrice = 60_000m, StrikeStep = 1_000m },
        new() { Symbol = "ETH", ReferencePrice = 3_000m, StrikeStep = 50m },
        new() { Symbol = "SPX", ReferencePrice = 6_800m, StrikeStep = 100m },
    ];

    public bool Enabled { get; set; }

    public int WeeklyExpiries { get; set; } = 4;

    public int MonthlyExpiries { get; set; } = 2;

    public decimal LowestStrikeShare { get; set; } = 0.5m;

    public decimal HighestStrikeShare { get; set; } = 1.5m;

    public SimulatedUnderlyingListing[] Underlyings { get; set; } = [];

    public IReadOnlyList<SimulatedUnderlyingListing> EffectiveUnderlyings => Underlyings.Length > 0 ? Underlyings : DefaultUnderlyings;
}

public sealed class SimulatedOptionChainCatalog(IOptions<SimulatedOptionCatalogOptions> options, TimeProvider timeProvider) : IOptionChainCatalog
{
    public const string Venue = "simulated";

    public string VenueName => Venue;

    public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        var catalog = options.Value;
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        foreach (var underlying in catalog.EffectiveUnderlyings)
        {
            var product = OptionProducts.Of(underlying.Symbol);
            foreach (var expiry in ExpiriesAfter(today, catalog.WeeklyExpiries, catalog.MonthlyExpiries).Select(product.LastTradingDayUpTo).Distinct())
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return ChainOf(underlying, expiry, catalog);
            }
        }
    }

    public static IReadOnlyList<DateOnly> ExpiriesAfter(DateOnly today, int weeklyExpiries, int monthlyExpiries)
    {
        var daysToFriday = ((int)DayOfWeek.Friday - (int)today.DayOfWeek + 7) % 7;
        var firstFriday = today.AddDays(daysToFriday == 0 ? 7 : daysToFriday);
        var weekly = Enumerable.Range(0, weeklyExpiries).Select(week => firstFriday.AddDays(7 * week));
        var monthly = Enumerable.Range(1, monthlyExpiries).Select(month => LastFridayOf(new DateOnly(today.Year, today.Month, 1).AddMonths(month)));
        return [.. weekly.Concat(monthly).Distinct().Order()];
    }

    public static string VenueSymbolOf(string underlyingSymbol, DateOnly expiry, decimal strike, OptionRight right) =>
        string.Create(CultureInfo.InvariantCulture, $"SIM-{underlyingSymbol}-{expiry:ddMMMyy}-{strike:0.##}-{(right == OptionRight.Call ? "C" : "P")}").ToUpperInvariant();

    private static DateOnly LastFridayOf(DateOnly firstOfMonth)
    {
        var last = firstOfMonth.AddMonths(1).AddDays(-1);
        return last.AddDays(-(((int)last.DayOfWeek - (int)DayOfWeek.Friday + 7) % 7));
    }

    private static ListOptionChainCommand ChainOf(SimulatedUnderlyingListing underlying, DateOnly expiry, SimulatedOptionCatalogOptions catalog)
    {
        var lowest = Math.Ceiling(underlying.ReferencePrice * catalog.LowestStrikeShare / underlying.StrikeStep) * underlying.StrikeStep;
        var strikes = new List<decimal>();
        for (var strike = lowest; strike <= underlying.ReferencePrice * catalog.HighestStrikeShare; strike += underlying.StrikeStep)
        {
            strikes.Add(strike);
        }

        var ticks = new TickSizeSchedule(0.5m, []);
        var options = strikes.SelectMany(strike => new[] { OptionRight.Call, OptionRight.Put }.Select(right => new ListedVenueOption(
            strike,
            right,
            new VenueListing(Venue, VenueSymbolOf(underlying.Symbol, expiry, strike, right), "USD", 1m, 0.1m, ticks))));
        return new ListOptionChainCommand(underlying.Symbol, expiry, strikes, [.. options]);
    }
}
