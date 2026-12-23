using MarketData.Entities;

namespace MarketData.UseCases;

public interface IVenueTradedVolumePublisher
{
    ValueTask<bool> PublishAsync(TradedSecond tradedSecond, CancellationToken cancellationToken);
}
