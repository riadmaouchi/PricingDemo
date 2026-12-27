using System.Collections.Concurrent;
using Quoting.Entities;
using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class MarketDaysForTests : IMarketDayHistory
{
    public static readonly MarketDaysForTests Shared = new();

    private readonly ConcurrentDictionary<string, IReadOnlyList<MarketDay>> daysByUnderlying = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> readings = new(StringComparer.Ordinal);

    public int ReadingsOf(string underlyingSymbol) => readings.GetValueOrDefault(underlyingSymbol);

    public void Record(string underlyingSymbol, DateOnly firstDay, IEnumerable<double> spotMovesInPercent)
    {
        var days = new List<MarketDay> { new(firstDay, 100, 50) };
        foreach (var move in spotMovesInPercent)
        {
            days.Add(new MarketDay(days[^1].Day.AddDays(1), days[^1].Spot * (1 + (move / 100)), 50));
        }

        daysByUnderlying[underlyingSymbol] = days;
    }

    public Task<IReadOnlyList<MarketDay>> FinishedDaysOfAsync(string underlyingSymbol)
    {
        readings.AddOrUpdate(underlyingSymbol, 1, (_, count) => count + 1);
        return Task.FromResult(daysByUnderlying.GetValueOrDefault(underlyingSymbol) ?? []);
    }
}
