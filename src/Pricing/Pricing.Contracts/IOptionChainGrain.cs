using Orleans.Concurrency;

namespace Pricing.Contracts;

[Alias("Pricing.IOptionChainGrain")]
public interface IOptionChainGrain : IGrainWithStringKey
{
    [Alias("WatchTheoreticalValues")]
    IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(CancellationToken cancellationToken);

    [Alias("WatchOptions")]
    IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchOptionsAsync(Guid[] optionIds, CancellationToken cancellationToken);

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

    [AlwaysInterleave]
    [Alias("DescribeOpportunities")]
    Task<ChainOpportunitiesReading> DescribeOpportunitiesAsync(double edgeThresholdInTicks);

    [AlwaysInterleave]
    [Alias("ValueWithVolatilityShift")]
    Task<IReadOnlyList<ShiftedTheoreticalValue>> ValueWithVolatilityShiftAsync(IReadOnlyList<Guid> optionIds, double shiftInVolatilityPoints);
}

[GenerateSerializer]
[Immutable]
[Alias("Pricing.ShiftedTheoreticalValue")]
public sealed record ShiftedTheoreticalValue(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] double TheoreticalValue);
