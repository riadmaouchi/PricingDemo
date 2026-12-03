using MarketData.Entities;

namespace MarketData.UseCases;

public interface IOptionQuoteSource
{
    string Venue { get; }

    IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync(CancellationToken cancellationToken);
}
