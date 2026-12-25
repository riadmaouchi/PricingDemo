using Instruments.Contracts.Products;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.Alpaca;

public sealed class AlpacaOptionQuoteSnapshot(IOptions<AlpacaOptions> options) : IVenueOptionQuoteSnapshot
{
    private readonly Dictionary<string, decimal> latestLevels = [with(StringComparer.Ordinal)];

    public string Venue => AlpacaOptionChains.VenueName;

    public TimeSpan? OwnPollingInterval => options.Value.OptionPollingInterval;

    public async Task<IReadOnlyList<OptionQuoteUpdate>> ReadAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, DateTimeOffset readAt, CancellationToken cancellationToken)
    {
        var quotes = new List<OptionQuoteUpdate>();
        foreach (var underlyingSymbol in underlyingSymbols.Where(symbol => OptionProducts.Of(symbol).IsOpenAt(readAt)))
        {
            var product = OptionProducts.Of(underlyingSymbol);
            foreach (var expiry in product.WeeklyExpiriesAfter(DateOnly.FromDateTime(readAt.UtcDateTime), options.Value.WeeklyExpiries))
            {
                StrikeWindow? window = latestLevels.TryGetValue(underlyingSymbol, out var level) ? StrikeWindow.Around(level, options.Value.StrikeRange) : null;
                var chain = await AlpacaOptionChains.ReadAsync(httpClient, underlyingSymbol, expiry, window, cancellationToken);
                if (ParityImpliedLevel.Of(chain) is { } implied)
                {
                    latestLevels[underlyingSymbol] = implied.Price;
                }

                quotes.AddRange(chain.Where(update => product.Follows(update.Quote.Strike)));
            }
        }

        return quotes;
    }
}
