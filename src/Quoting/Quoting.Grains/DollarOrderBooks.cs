using Pricing.Contracts;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

public sealed class DollarOrderBooks(IGrainFactory grains, IVenueOrderBooks orderBooks)
{
    public static decimal? DollarsPerTokenOf(string currency, IEnumerable<StablecoinPegReading> pegs) =>
        pegs.FirstOrDefault(peg => peg.Token == currency) is { ReferenceCurrency: VenueOrderBook.Dollar, Status: "Held" or "Strained", PriceInReference: { } price }
            ? (decimal)price
            : null;

    public async Task<IReadOnlyList<VenueOrderBook>> ReadAsync(string underlyingSymbol, string? venue = null)
    {
        var books = await orderBooks.ReadAsync(underlyingSymbol, venue);
        if (books.All(book => book.IsInDollars))
        {
            return books;
        }

        var pegs = await grains.GetGrain<IStablecoinPegsGrain>(IStablecoinPegsGrain.Key).DescribePegsAsync();
        return
        [
            .. books
                .Select(book => book.IsInDollars ? book : InDollars(book, pegs))
                .OfType<VenueOrderBook>(),
        ];
    }

    private static VenueOrderBook? InDollars(VenueOrderBook book, IEnumerable<StablecoinPegReading> pegs) =>
        DollarsPerTokenOf(book.QuoteCurrency, pegs) is { } dollarsPerToken ? book.InDollarsAt(dollarsPerToken) : null;
}
