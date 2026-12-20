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
}

public sealed record DeskHedge(Guid HedgeId, string UnderlyingSymbol, HedgeSide Side, decimal Units, decimal Price, string Venue, DateTimeOffset ExecutedAt, string DecidedBy)
{
    public const int KeptHedges = 50;
    public static readonly DateOnly HeldWithoutExpiry = DateOnly.MaxValue;

    public decimal DollarDelta => (Side == HedgeSide.Buy ? 1 : -1) * Units * Price;

    public ChainGreeks Greeks => new(UnderlyingSymbol, HeldWithoutExpiry, DollarDelta, 0m);

    public static HedgeRefusal? RefusalOf(decimal units) => units > 0 ? null : HedgeRefusal.NothingToHedge;
}
