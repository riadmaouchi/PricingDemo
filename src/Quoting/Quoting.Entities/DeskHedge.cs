namespace Quoting.Entities;

public enum HedgeSide
{
    Buy,
    Sell,
}

public enum HedgeRefusal
{
    NothingToHedge,
    NoVenuePrice,
    AwaitingVenue,
}

public sealed record DeskHedge(Guid HedgeId, string UnderlyingSymbol, HedgeSide Side, decimal Units, decimal Price, string Venue, DateTimeOffset ExecutedAt, string DecidedBy)
{
    public const int KeptHedges = 50;
    public static readonly DateOnly HeldWithoutExpiry = DateOnly.MaxValue;

    public decimal DollarDelta => (Side == HedgeSide.Buy ? 1 : -1) * Units * Price;

    public ChainGreeks Greeks => new(UnderlyingSymbol, HeldWithoutExpiry, DollarDelta, 0m);

    public ChainHoldings Holdings => new(UnderlyingSymbol, HeldWithoutExpiry, [new HeldUnits(HeldUnits.Underlying, (Side == HedgeSide.Buy ? 1 : -1) * Units)]);

    public static HedgeRefusal? RefusalOf(decimal units) => units > 0 ? null : HedgeRefusal.NothingToHedge;
}

public sealed record PackageDeltaHedge(string UnderlyingSymbol, HedgeSide Side, decimal Units, decimal Price)
{
    public decimal ClientDollarDelta => (Side == HedgeSide.Buy ? 1 : -1) * Units * Price;

    public ChainGreeks DeskGreeks => new(UnderlyingSymbol, DeskHedge.HeldWithoutExpiry, -ClientDollarDelta, 0m);

    public ChainHoldings DeskHoldings => new(UnderlyingSymbol, DeskHedge.HeldWithoutExpiry, [new HeldUnits(HeldUnits.Underlying, (Side == HedgeSide.Buy ? -1 : 1) * Units)]);

    public static PackageDeltaHedge? Cancelling(string underlyingSymbol, decimal clientOptionDollarDelta, double spotPrice)
    {
        if (clientOptionDollarDelta == 0m || !double.IsFinite(spotPrice) || spotPrice <= 0)
        {
            return null;
        }

        var price = decimal.Round((decimal)spotPrice, 8);
        var units = decimal.Round(Math.Abs(clientOptionDollarDelta) / price, 8);
        if (units == 0m)
        {
            return null;
        }

        var side = clientOptionDollarDelta > 0 ? HedgeSide.Sell : HedgeSide.Buy;
        return new PackageDeltaHedge(underlyingSymbol, side, units, price);
    }
}
