using Pricing.Contracts;
using Quoting.Entities;

namespace Quoting.Adapters;

public static class PricingInputsOfTheoreticalValues
{
    public static OptionPricingInputs ToPricingInputs(this OptionTheoreticalValueLine line, OptionChainTheoreticalValuesUpdate? update = null) =>
        new(
            double.IsFinite(line.DeskFairValue) ? line.DeskFairValue : line.TheoreticalValue,
            AmountOrZero(line.TickSize),
            new ScreenMarket(PriceOrNone(line.BidPrice), AmountOrZero(line.BidAmount), PriceOrNone(line.AskPrice), AmountOrZero(line.AskAmount)),
            new PricingConditions(
                double.IsFinite(line.DeskVolatility) ? line.DeskVolatility : line.ModelVolatility,
                line.Vega,
                update?.Forward ?? double.NaN,
                update?.SpotPrice ?? double.NaN,
                update?.PricingParametersVersion ?? 0,
                update?.VolatilitySource,
                update?.CarrySource,
                line.TheoreticalValue,
                update?.DeskMarksVersion ?? 0,
                update?.ValuedAt ?? default,
                update?.IsSpotStale ?? false,
                update?.IsExpired ?? false,
                line.Delta));

    private static decimal? PriceOrNone(double price) => double.IsFinite(price) && price > 0 ? decimal.Round((decimal)price, 8) : null;

    private static decimal AmountOrZero(double amount) => double.IsFinite(amount) && amount > 0 ? decimal.Round((decimal)amount, 8) : 0m;
}
