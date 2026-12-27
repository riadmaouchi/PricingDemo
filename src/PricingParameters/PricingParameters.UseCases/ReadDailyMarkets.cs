using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public readonly record struct DailyMarket(DateOnly Day, double Price, double ImpliedVolatility);

public interface IDailyMarketSource
{
    Task<IReadOnlyList<DailyMarket>> ListFinishedDaysAsync(string underlyingSymbol, CancellationToken cancellationToken);
}

public sealed class ReadDailyMarkets(IDailyMarketSource source)
{
    public Task<IReadOnlyList<DailyMarket>> ListAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        source.ListFinishedDaysAsync(UnderlyingPricingParameters.NormalizeUnderlyingSymbol(underlyingSymbol), cancellationToken);
}
