using Orleans.Concurrency;

namespace Pricing.Contracts;

[Alias("Pricing.IOptionChainGrain")]
public interface IOptionChainGrain : IGrainWithStringKey
{
    [Alias("WatchTheoreticalValues")]
    IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(CancellationToken cancellationToken);

    [OneWay]
    [Alias("QuoteSpot")]
    Task QuoteSpotAsync(double price, DateTimeOffset quotedAt);

    [OneWay]
    [Alias("RefreshListedChain")]
    Task RefreshListedChainAsync();

    [OneWay]
    [Alias("QuoteMarket")]
    Task QuoteMarketAsync(OptionChainMarketQuotes marketQuotes);

    [OneWay]
    [Alias("ApplyPricingParameters")]
    Task ApplyPricingParametersAsync(UnderlyingPricingParametersUpdate pricingParameters);

    [Alias("ApplyDeskVolatilityMarks")]
    Task ApplyDeskVolatilityMarksAsync(double atTheMoneyShift, double skewShift, long version);

    [AlwaysInterleave]
    [Alias("DescribePricingInputs")]
    Task<PricingInputsReading?> DescribePricingInputsAsync();
}
