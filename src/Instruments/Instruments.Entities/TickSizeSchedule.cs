namespace Instruments.Entities;

public sealed record TickSizeSchedule
{
    public TickSizeSchedule(decimal baseTickSize, IReadOnlyList<TickSizeStep> steps)
    {
        if (baseTickSize <= 0 || steps.Any(step => step.TickSize <= 0 || step.FromPrice <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(baseTickSize), "Tick sizes and step prices must be positive.");
        }

        BaseTickSize = baseTickSize;
        Steps = [.. steps.OrderBy(step => step.FromPrice)];
    }

    public decimal BaseTickSize { get; }

    public IReadOnlyList<TickSizeStep> Steps { get; }

    public static TickSizeSchedule Uniform(decimal tickSize) => new(tickSize, []);

    public decimal TickSizeAt(decimal price)
    {
        var tickSize = BaseTickSize;
        foreach (var step in Steps)
        {
            if (price < step.FromPrice)
            {
                break;
            }

            tickSize = step.TickSize;
        }

        return tickSize;
    }

    public decimal RoundBidDown(decimal price)
    {
        var tickSize = TickSizeAt(price);
        return Math.Floor(price / tickSize) * tickSize;
    }

    public decimal RoundAskUp(decimal price)
    {
        var tickSize = TickSizeAt(price);
        var roundedUp = Math.Ceiling(price / tickSize) * tickSize;
        var tickAtRoundedPrice = TickSizeAt(roundedUp);
        return tickAtRoundedPrice == tickSize ? roundedUp : Math.Ceiling(roundedUp / tickAtRoundedPrice) * tickAtRoundedPrice;
    }

    public bool IsOnTick(decimal price) => price % TickSizeAt(price) == 0;

    public bool Equals(TickSizeSchedule? other) =>
        other is not null && BaseTickSize == other.BaseTickSize && Steps.SequenceEqual(other.Steps);

    public override int GetHashCode() => Steps.Aggregate(BaseTickSize.GetHashCode(), HashCode.Combine);
}
