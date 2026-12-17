using BenchmarkDotNet.Attributes;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.Grains;
using Pricing.UseCases;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class OptionChainRevaluationBenchmarks
{
    private static readonly DateTimeOffset ValuationTime = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly UnderlyingMarket BitcoinMarket = new(60_000, 0.55, 0.04, 0);

    private OptionChain chain = null!;
    private ListedOption[] listedOptions = null!;
    private OptionValuation[] valuations = null!;
    private OptionChainPricingSheet pricingSheet = null!;
    private OptionChainPricingSheet quotedPricingSheet = null!;
    private OptionMarketQuote[] marketQuotes = null!;
    private OptionImpliedVolatilities[] impliedVolatilities = null!;
    private double yearsToExpiry;
    private SmileObservation[] smileObservations = null!;
    private OptionChainPricingSheet markedPricingSheet = null!;
    private double[] modelVolatilities = null!;
    private double[] deskFairValues = null!;
    private double[] deskVolatilities = null!;

    [Params(50, 500, 2_000)]
    public int StrikeCount { get; set; }

    [GlobalSetup]
    public void ListChain()
    {
        listedOptions =
        [
            .. Enumerable.Range(0, StrikeCount).SelectMany(index => new[]
            {
                new ListedOption(Guid.NewGuid(), OptionRight.Call, 30_000 + (index * 50)),
                new ListedOption(Guid.NewGuid(), OptionRight.Put, 30_000 + (index * 50)),
            }),
        ];
        chain = new OptionChain(new OptionChainKey("BTC", new DateOnly(2026, 12, 25)), listedOptions, OptionChain.DefaultExpiryCutoff);
        valuations = new OptionValuation[chain.Count];
        yearsToExpiry = YearFraction.Actual365Fixed(ValuationTime, chain.ExpiresAt);
        pricingSheet = new OptionChainPricingSheet(chain, new UnderlyingPricingParameters(0.55, 0.04, 0, 1), TimeSpan.FromSeconds(5));
        pricingSheet.QuoteSpot(new SpotQuote(60_000, ValuationTime));
        marketQuotes = [.. listedOptions.Select(option =>
        {
            var bid = BlackScholesModel.Value(BitcoinMarket with { Volatility = 0.52 }, option.Right, option.Strike, yearsToExpiry).TheoreticalValue;
            var ask = BlackScholesModel.Value(BitcoinMarket with { Volatility = 0.58 }, option.Right, option.Strike, yearsToExpiry).TheoreticalValue;
            return new OptionMarketQuote(bid, ask, 0.55);
        })];
        impliedVolatilities = new OptionImpliedVolatilities[chain.Count];
        quotedPricingSheet = new OptionChainPricingSheet(chain, new UnderlyingPricingParameters(0.55, 0.04, 0, 1), TimeSpan.FromSeconds(5));
        quotedPricingSheet.QuoteSpot(new SpotQuote(60_000, ValuationTime));
        chain.ImplyVolatilitiesInto(BitcoinMarket, ValuationTime, marketQuotes, impliedVolatilities);
        smileObservations = new SmileObservation[chain.Count];
        smileObservations = smileObservations[..chain.SmileObservationsInto(chain.ForwardOf(BitcoinMarket, ValuationTime), marketQuotes, impliedVolatilities, smileObservations)];
        quotedPricingSheet.QuoteMarket("deribit", ValuationTime, [.. listedOptions.Select((option, index) => new VenueOptionQuote(option.Strike, option.Right, marketQuotes[index]))]);
        markedPricingSheet = new OptionChainPricingSheet(chain, new UnderlyingPricingParameters(0.55, 0.04, 0, 1), TimeSpan.FromSeconds(5));
        markedPricingSheet.QuoteSpot(new SpotQuote(60_000, ValuationTime));
        markedPricingSheet.QuoteMarket("deribit", ValuationTime, [.. listedOptions.Select((option, index) => new VenueOptionQuote(option.Strike, option.Right, marketQuotes[index]))]);
        markedPricingSheet.ApplyDeskMarks(new DeskVolatilityMarks(2, -1), 1);
        modelVolatilities = new double[chain.Count];
        deskFairValues = new double[chain.Count];
        deskVolatilities = new double[chain.Count];
        chain.RevalueInto(BitcoinMarket, ValuationTime, smile: null, valuations, modelVolatilities);
    }

    [Benchmark(Baseline = true)]
    public OptionValuation ValueEachOptionIndependently()
    {
        for (var index = 0; index < listedOptions.Length; index++)
        {
            var option = listedOptions[index];
            valuations[index] = BlackScholesModel.Value(BitcoinMarket, option.Right, option.Strike, yearsToExpiry);
        }

        return valuations[^1];
    }

    [Benchmark]
    public OptionValuation RevalueChainSharingTheExpirySlice()
    {
        chain.RevalueInto(BitcoinMarket, ValuationTime, valuations);
        return valuations[^1];
    }

    [Benchmark]
    public double ValueTheDeskFairWithMarks()
    {
        chain.DeskFairValuesInto(BitcoinMarket, ValuationTime, new DeskVolatilityMarks(2, -1), valuations, modelVolatilities, deskFairValues, deskVolatilities);
        return deskFairValues[^1];
    }

    [Benchmark]
    public OptionChainTheoreticalValuesUpdate RevalueQuotedChainWithDeskMarksAndBuildPublishedUpdate() =>
        markedPricingSheet.ToUpdate(markedPricingSheet.Revalue(ValuationTime)!);

    [Benchmark]
    public OptionChainTheoreticalValuesUpdate RevalueAndBuildPublishedUpdate() => pricingSheet.ToUpdate(pricingSheet.Revalue(ValuationTime)!);

    [Benchmark]
    public OptionImpliedVolatilities ImplyMarketVolatilitiesOfTheChain()
    {
        chain.ImplyVolatilitiesInto(BitcoinMarket, ValuationTime, marketQuotes, impliedVolatilities);
        return impliedVolatilities[^1];
    }

    [Benchmark]
    public OptionChainTheoreticalValuesUpdate RevalueQuotedChainAndBuildPublishedUpdate() =>
        quotedPricingSheet.ToUpdate(quotedPricingSheet.Revalue(ValuationTime)!);

    [Benchmark]
    public VolatilitySmile? CalibrateSmileOfTheChain() =>
        SmileCalibration.Fit(smileObservations, chain.ForwardOf(BitcoinMarket, ValuationTime), yearsToExpiry);
}
