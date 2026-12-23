namespace Quoting.Entities;

public enum RestingSliceRefusal
{
    NothingToRest,
    NoLimitPrice,
    ShownSizeOutOfRange,
}

public readonly record struct VenueTrade(DateTimeOffset At, decimal Price, decimal Quantity);

public readonly record struct RestingFill(DateTimeOffset At, decimal Price, decimal Units);

public sealed class RestingSlice
{
    private readonly List<RestingFill> fills = [];
    private readonly decimal filledBefore;

    private RestingSlice(HedgeSide side, decimal units, decimal limitPrice, decimal shownSize, decimal filledBefore, decimal shown)
    {
        Side = side;
        Units = units;
        LimitPrice = limitPrice;
        ShownSize = shownSize;
        Shown = shown;
        this.filledBefore = filledBefore;
    }

    public HedgeSide Side { get; }

    public decimal Units { get; }

    public decimal LimitPrice { get; }

    public decimal ShownSize { get; }

    public decimal Shown { get; private set; }

    public decimal Filled => filledBefore + fills.Sum(fill => fill.Units);

    public decimal Hidden => Units - Filled - Shown;

    public bool IsIceberg => ShownSize < Units;

    public bool IsDone => Filled >= Units;

    public IReadOnlyList<RestingFill> Fills => fills;

    public static RestingSliceRefusal? RefusalOf(decimal units, decimal? limitPrice, decimal? shownSize) =>
        units <= 0m ? RestingSliceRefusal.NothingToRest
        : limitPrice is not > 0m ? RestingSliceRefusal.NoLimitPrice
        : shownSize is { } shown && (shown <= 0m || shown > units) ? RestingSliceRefusal.ShownSizeOutOfRange
        : null;

    public static RestingSlice Rest(HedgeSide side, decimal units, decimal limitPrice, decimal? shownSize = null) =>
        RefusalOf(units, limitPrice, shownSize) is { } refusal
            ? throw new RestingSliceRefusedException(refusal)
            : new RestingSlice(side, units, limitPrice, shownSize ?? units, 0m, shownSize ?? units);

    public static RestingSlice Restored(HedgeSide side, decimal units, decimal limitPrice, decimal? shownSize, decimal filled, decimal? shown) =>
        new(side, units, limitPrice, shownSize ?? units, filled, Math.Min(shown ?? shownSize ?? units, units - filled));

    public bool IsTradedThrough(decimal tradePrice) =>
        Side == HedgeSide.Buy ? tradePrice < LimitPrice : tradePrice > LimitPrice;

    public RestingFill? MatchAgainst(VenueTrade trade)
    {
        if (IsDone || trade.Quantity <= 0m || !IsTradedThrough(trade.Price))
        {
            return null;
        }

        var units = Math.Min(Shown, trade.Quantity);
        var fill = new RestingFill(trade.At, LimitPrice, units);
        fills.Add(fill);
        Shown -= units;
        if (Shown <= 0m)
        {
            Shown = Math.Min(ShownSize, Units - Filled);
        }

        return fill;
    }
}

public sealed class RestingSliceRefusedException(RestingSliceRefusal refusal)
    : Exception($"The resting slice is refused: {refusal}.")
{
    public RestingSliceRefusal Refusal { get; } = refusal;
}
