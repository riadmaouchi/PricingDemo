namespace Quoting.Entities;

public readonly record struct PackageRisk(QuotedStrategy Strategy, PackageMarket Market, decimal ContractMultiplier, bool HedgesDelta)
{
    public TradeExposure ExposureAt(decimal packagePrice, decimal quantity)
    {
        var market = Market;
        var legs = Strategy.Legs.Select(leg => (leg.Ratio, Inputs: market.InputsOf(leg))).ToArray();
        var units = quantity * ContractMultiplier;
        return new TradeExposure(
            quantity * legs.Sum(leg => leg.Ratio),
            Math.Abs(packagePrice) * units,
            units * legs.Sum(leg => leg.Ratio * AmountOf(Math.Abs(leg.Inputs.TheoreticalValue))),
            units * legs.Sum(leg => leg.Ratio * AmountOf(leg.Inputs.Conditions.SpotPrice)),
            units * legs.Sum(leg => leg.Ratio * AmountOf(Math.Abs(leg.Inputs.Conditions.Vega) / 100)));
    }

    public IReadOnlyList<ChainGreeks> DeskGreeksOf(ClientSide side, decimal quantity)
    {
        var options = DeskOptionGreeksOf(side, quantity);
        return DeltaHedgeOf(options) is { } hedge ? [.. options, hedge.DeskGreeks] : options;
    }

    public IReadOnlyList<ChainHoldings> DeskHoldingsOf(ClientSide side, decimal quantity)
    {
        var deskUnits = DeskUnitsOf(side, quantity);
        ChainHoldings[] options =
        [
            .. Strategy.Legs
                .GroupBy(leg => (leg.Option.UnderlyingSymbol, leg.Option.ExpiryDate))
                .Select(chain => new ChainHoldings(chain.Key.UnderlyingSymbol, chain.Key.ExpiryDate, [.. chain.Select(leg => new HeldUnits(leg.Option.OptionId, deskUnits * leg.Sign * leg.Ratio))])),
        ];
        return DeltaHedgeOf(side, quantity) is { } hedge ? [.. options, hedge.DeskHoldings] : options;
    }

    public PackageDeltaHedge? DeltaHedgeOf(ClientSide side, decimal quantity) => DeltaHedgeOf(DeskOptionGreeksOf(side, quantity));

    private PackageDeltaHedge? DeltaHedgeOf(IReadOnlyList<ChainGreeks> deskOptionGreeks) =>
        HedgesDelta
            ? PackageDeltaHedge.Cancelling(Strategy.FirstOption.UnderlyingSymbol, -deskOptionGreeks.Sum(chain => chain.DollarDelta), Market.InputsOf(Strategy.Legs[0]).Conditions.SpotPrice)
            : null;

    private IReadOnlyList<ChainGreeks> DeskOptionGreeksOf(ClientSide side, decimal quantity)
    {
        var market = Market;
        var deskUnits = DeskUnitsOf(side, quantity);
        return
        [
            .. Strategy.Legs
                .Select(leg => (leg, Inputs: market.InputsOf(leg)))
                .GroupBy(entry => (entry.leg.Option.UnderlyingSymbol, entry.leg.Option.ExpiryDate))
                .Select(chain => new ChainGreeks(
                    chain.Key.UnderlyingSymbol,
                    chain.Key.ExpiryDate,
                    chain.Sum(entry => deskUnits * entry.leg.Sign * entry.leg.Ratio * AmountOf(entry.Inputs.Conditions.Delta * entry.Inputs.Conditions.SpotPrice)),
                    chain.Sum(entry => deskUnits * entry.leg.Sign * entry.leg.Ratio * AmountOf(entry.Inputs.Conditions.Vega / 100)))),
        ];
    }

    private decimal DeskUnitsOf(ClientSide side, decimal quantity) => (side == ClientSide.Buy ? -1 : 1) * quantity * ContractMultiplier;

    private static decimal AmountOf(double value) => double.IsFinite(value) ? decimal.Round((decimal)value, 8) : 0m;
}
