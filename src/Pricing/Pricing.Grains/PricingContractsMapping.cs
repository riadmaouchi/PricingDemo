using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Grains;

public static class PricingContractsMapping
{
    public static UnderlyingPricingParameters ToPricingParameters(this UnderlyingPricingParametersUpdate update) =>
        new(update.Volatility, update.RiskFreeRate, update.DividendYield, update.Version, update.ForcesVolatility, update.ForcesCarry)
        {
            ExpiryHolds = [.. (update.ExpiryHolds ?? []).Select(hold => new ExpiryPricingHold(hold.ExpiryDate, hold.Volatility, hold.RiskFreeRate, hold.DividendYield))],
        };

    public static PricingInputsReading ToReading(this ChainPricingInputs inputs) =>
        new(
            inputs.Parameters.Version,
            inputs.Parameters.Volatility,
            inputs.Parameters.RiskFreeRate,
            inputs.Parameters.DividendYield,
            inputs.Parameters.ForcesVolatility,
            inputs.Parameters.ForcesCarry,
            inputs.SpotPrice,
            inputs.YearsToExpiry,
            inputs.Forward,
            inputs.VolatilitySource,
            inputs.SmileStrikes,
            inputs.AtTheMoneyVolatility,
            inputs.CarrySource,
            inputs.PairedStrikes,
            inputs.RiskFreeRate,
            inputs.DividendYield,
            inputs.DiscountFactor,
            inputs.FuturesVenues);

    public static OptionRoutingReading ToReading(this OptionRouting routing) =>
        new(ToReading(routing.Route), routing.BestSingleVenue is { } best ? ToReading(best) : null, routing.SavedInDollars);

    private static OptionRouteReading ToReading(OptionRoute route) =>
        new(
            route.Quantity,
            route.QuantityWithoutVenue,
            route.AveragePrice,
            route.FeesInDollars,
            route.CostInDollars,
            [.. route.Shares.Select(share => new OptionRouteShareReading(share.Venue, share.Quantity, share.Price, share.FeesInDollars, [.. share.PremiumCurrencies]))]);

    public static ChainOpportunitiesReading ToReading(this ChainOpportunities opportunities) =>
        new(
            [
                .. opportunities.Edges.Select(opportunity => new EdgeReading(
                    opportunity.OptionId,
                    opportunity.Strike,
                    CodeOf(opportunity.Right),
                    opportunity.Edge.Action == EdgeAction.Buy,
                    opportunity.Edge.Price,
                    opportunity.Edge.Amount,
                    opportunity.FairValue,
                    opportunity.Edge.InDollars,
                    opportunity.Edge.InTicks)),
            ],
            [
                .. opportunities.CrossedMarkets.Select(opportunity => new CrossedMarketReading(
                    opportunity.OptionId,
                    opportunity.Strike,
                    CodeOf(opportunity.Right),
                    VenueNameOf(opportunity.Market.BuyVenue),
                    opportunity.Market.BuyPrice,
                    VenueNameOf(opportunity.Market.SellVenue),
                    opportunity.Market.SellPrice,
                    opportunity.Market.Amount,
                    opportunity.Market.FeesInDollars,
                    opportunity.Market.NetInDollars)),
            ]);

    private static OptionRightCode CodeOf(OptionRight right) => right == OptionRight.Call ? OptionRightCode.Call : OptionRightCode.Put;

    private static string VenueNameOf(int venue) => OptionMarketVenues.Names.ElementAtOrDefault(venue) ?? "unknown";

    public static OptionChainTheoreticalValuesUpdate ToUpdate(this OptionChainPricingSheet sheet, OptionChainTheoreticalValues values)
    {
        var valuations = sheet.LatestValuations;
        var optionIds = sheet.Chain.OptionIds;
        var rights = sheet.Chain.Rights;
        var strikes = sheet.Chain.Strikes;
        var marketQuotes = sheet.LatestMarketQuotes;
        var impliedVolatilities = sheet.LatestImpliedVolatilities;
        var tickSizes = sheet.LatestTickSizes;
        var modelVolatilities = sheet.LatestModelVolatilities;
        var count = valuations.Length;
        var codes = new OptionRightCode[count];
        var theoreticalValues = new double[count];
        var deltas = new double[count];
        var gammas = new double[count];
        var vegas = new double[count];
        var thetas = new double[count];
        var rhos = new double[count];
        var bidPrices = new double[count];
        var askPrices = new double[count];
        var bidImpliedVolatilities = new double[count];
        var midImpliedVolatilities = new double[count];
        var askImpliedVolatilities = new double[count];
        var markImpliedVolatilities = new double[count];
        var bidAmounts = new double[count];
        var askAmounts = new double[count];
        var bidVenues = new int[count];
        var askVenues = new int[count];
        for (var index = 0; index < count; index++)
        {
            var valuation = valuations[index];
            var marketQuote = marketQuotes[index];
            var implied = impliedVolatilities[index];
            codes[index] = CodeOf(rights[index]);
            theoreticalValues[index] = valuation.TheoreticalValue;
            deltas[index] = valuation.Delta;
            gammas[index] = valuation.Gamma;
            vegas[index] = valuation.Vega;
            thetas[index] = valuation.Theta;
            rhos[index] = valuation.Rho;
            bidPrices[index] = marketQuote.BidPrice;
            askPrices[index] = marketQuote.AskPrice;
            bidImpliedVolatilities[index] = implied.Bid;
            midImpliedVolatilities[index] = implied.Mid;
            askImpliedVolatilities[index] = implied.Ask;
            markImpliedVolatilities[index] = marketQuote.MarkImpliedVolatility;
            bidAmounts[index] = marketQuote.BidAmount;
            askAmounts[index] = marketQuote.AskAmount;
            bidVenues[index] = marketQuote.BidVenue;
            askVenues[index] = marketQuote.AskVenue;
        }

        var columns = new OptionTheoreticalValueColumns(
            optionIds.ToArray(),
            codes,
            strikes.ToArray(),
            theoreticalValues,
            deltas,
            gammas,
            vegas,
            thetas,
            rhos,
            bidPrices,
            askPrices,
            bidImpliedVolatilities,
            midImpliedVolatilities,
            askImpliedVolatilities,
            markImpliedVolatilities,
            tickSizes.ToArray(),
            bidAmounts,
            askAmounts,
            modelVolatilities.ToArray(),
            bidVenues,
            askVenues,
            sheet.LatestDeskFairValues.ToArray(),
            sheet.LatestDeskVolatilities.ToArray());

        return new OptionChainTheoreticalValuesUpdate(
            values.Chain.UnderlyingSymbol,
            values.Chain.ExpiryDate,
            values.Sequence,
            values.ValuedAt,
            values.Spot.Price,
            values.Spot.QuotedAt,
            values.PricingParametersVersion,
            values.IsSpotStale,
            values.IsExpired,
            columns,
            sheet.LatestSmile?.AtTheMoneyVolatility ?? sheet.PricingParameters?.Volatility ?? double.NaN,
            sheet.LatestForward,
            sheet.LatestVolatilitySource,
            sheet.LatestCarrySource,
            sheet.DeskMarks.AtTheMoneyShift,
            sheet.DeskMarks.SkewShift,
            sheet.DeskMarksVersion);
    }

    public static IEnumerable<VenueOptionTick> ToVenueOptionTicks(this OptionChainMarketQuotes marketQuotes) =>
        marketQuotes.Quotes.Select(line => new VenueOptionTick(
            line.VenueSymbol,
            line.Strike,
            line.Right == OptionRightCode.Call ? OptionRight.Call : OptionRight.Put,
            new OptionMarketQuote(line.BidPrice, line.AskPrice, line.MarkImpliedVolatility, line.BidAmount, line.AskAmount),
            line.QuotedAt));

    public static VenueForwardQuote ToVenueForward(this VenueForwardLine line) =>
        new(line.Price, line.IndexPrice, line.IsFuturesPrice, line.QuotedAt);

    public static VenueForwardLine ToLine(this VenueForwardQuote forward) =>
        new(forward.Price, forward.IndexPrice, forward.IsFuturesPrice, forward.QuotedAt);

    public static OptionChainMarketQuotes ToMarketQuotes(this VenueChainQuotes chainQuotes, string venue) =>
        new(venue, chainQuotes.LatestQuotedAt, [.. chainQuotes.Latest.Select(tick => new OptionMarketQuoteLine(
            tick.Strike,
            CodeOf(tick.Right),
            tick.Quote.BidPrice,
            tick.Quote.AskPrice,
            tick.Quote.MarkImpliedVolatility,
            tick.Quote.BidAmount,
            tick.Quote.AskAmount,
            tick.QuotedAt,
            tick.VenueSymbol))],
            chainQuotes.LatestForward?.ToLine());

    public static VenueOptionQuote[] ToVenueQuotes(this OptionChainMarketQuotes marketQuotes)
    {
        var venue = OptionMarketVenues.CodeOf(marketQuotes.Venue);
        return [.. marketQuotes.Quotes.Select(line => new VenueOptionQuote(
            line.Strike,
            line.Right == OptionRightCode.Call ? OptionRight.Call : OptionRight.Put,
            new OptionMarketQuote(line.BidPrice, line.AskPrice, line.MarkImpliedVolatility, line.BidAmount, line.AskAmount, venue, venue)))];
    }
}
