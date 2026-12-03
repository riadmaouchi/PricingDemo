using MarketData.Entities;

namespace MarketData.UseCases;

public interface IOptionChainQuotesPublisher
{
    ValueTask<bool> PublishAsync(OptionChainQuotes chainQuotes, CancellationToken cancellationToken);
}
