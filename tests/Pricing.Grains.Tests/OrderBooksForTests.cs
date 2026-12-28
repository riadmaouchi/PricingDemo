using System.Collections.Concurrent;
using Quoting.Entities;
using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class OrderBooksForTests : IVenueOrderBooks
{
    public static readonly OrderBooksForTests Shared = new();

    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<VenueOrderBook>>> booksByUnderlying = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, int> readings = new(StringComparer.Ordinal);

    public int ReadingsOf(string underlyingSymbol) => readings.GetValueOrDefault(underlyingSymbol);

    public void Show(string underlyingSymbol, params VenueOrderBook[] books) => booksByUnderlying[underlyingSymbol] = Task.FromResult<IReadOnlyList<VenueOrderBook>>(books);

    public void Answer(string underlyingSymbol, Task<IReadOnlyList<VenueOrderBook>> books) => booksByUnderlying[underlyingSymbol] = books;

    public Task<IReadOnlyList<VenueOrderBook>> ReadAsync(string underlyingSymbol, string? venue = null)
    {
        readings.AddOrUpdate(underlyingSymbol, 1, (_, count) => count + 1);
        return booksByUnderlying.GetValueOrDefault(underlyingSymbol) ?? Task.FromResult<IReadOnlyList<VenueOrderBook>>([]);
    }
}
