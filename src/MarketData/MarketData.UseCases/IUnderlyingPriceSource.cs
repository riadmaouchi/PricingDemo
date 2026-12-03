using MarketData.Entities;

namespace MarketData.UseCases;

public interface IUnderlyingPriceSource
{
    IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesAsync(CancellationToken cancellationToken);
}
