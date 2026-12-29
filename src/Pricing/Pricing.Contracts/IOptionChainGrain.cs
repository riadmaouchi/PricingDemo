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
    [Alias("DescribeRoute")]
    Task<OptionRoutingReading?> DescribeRouteAsync(Guid optionId, bool isToBuy, decimal quantity);

    [AlwaysInterleave]
    [Alias("ValueWithVolatilityShift")]
    Task<IReadOnlyList<ShiftedTheoreticalValue>> ValueWithVolatilityShiftAsync(IReadOnlyList<Guid> optionIds, double shiftInVolatilityPoints);

    [AlwaysInterleave]
    [Alias("ValueUnderStress")]
    Task<IReadOnlyList<StressedTheoreticalValue>> ValueUnderStressAsync(IReadOnlyList<Guid> optionIds, IReadOnlyList<MarketMoveLine> moves);
}

[GenerateSerializer]
[Immutable]
[Alias("Pricing.MarketMoveLine")]
public sealed record MarketMoveLine(
    [property: Id(0)] double SpotMoveInPercent,
    [property: Id(1)] double VolatilityMoveInPoints);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.StressedTheoreticalValue")]
public sealed record StressedTheoreticalValue(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] double TheoreticalValue,
    [property: Id(2)] double[] ValuesAfterEachMove);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.ShiftedTheoreticalValue")]
public sealed record ShiftedTheoreticalValue(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] double TheoreticalValue);
