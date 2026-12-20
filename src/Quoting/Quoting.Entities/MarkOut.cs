namespace Quoting.Entities;

public sealed record MarkOutPoint(long HorizonInMilliseconds, decimal PackageMid, decimal DeskMarkOutPerPackage, DateTimeOffset ReadAt);

public sealed record MarkOutSchedule(IReadOnlyList<TimeSpan> Horizons, TimeSpan GiveUpAfter)
{
    public static readonly MarkOutSchedule Default = new([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(60)], TimeSpan.FromMinutes(2));

    public TimeSpan? NextHorizonDue(Trade trade, IReadOnlyCollection<MarkOutPoint> taken, DateTimeOffset now) =>
        Horizons
            .Where(horizon => taken.All(point => point.HorizonInMilliseconds != (long)horizon.TotalMilliseconds))
            .Cast<TimeSpan?>()
            .FirstOrDefault(horizon => now - trade.ExecutedAt >= horizon);

    public bool IsComplete(Trade? trade, IReadOnlyCollection<MarkOutPoint> taken, DateTimeOffset now) =>
        trade is null
        || taken.Count >= Horizons.Count
        || now - trade.ExecutedAt >= GiveUpAfter;
}

public static class MarkOut
{
    public static decimal? MidOf(OptionPricingInputs inputs)
    {
        if (inputs.Screen is { Bid: { } bid, Ask: { } ask } && bid > 0 && ask >= bid)
        {
            return (bid + ask) / 2;
        }

        return double.IsFinite(inputs.TheoreticalValue) && inputs.TheoreticalValue >= 0
            ? decimal.Round((decimal)inputs.TheoreticalValue, 8)
            : null;
    }

    public static decimal? PackageMidOf(QuotedStrategy strategy, IReadOnlyDictionary<Guid, decimal> legMids)
    {
        decimal mid = 0;
        foreach (var leg in strategy.Legs)
        {
            if (!legMids.TryGetValue(leg.Option.OptionId, out var legMid))
            {
                return null;
            }

            mid += leg.Sign * leg.Ratio * legMid;
        }

        return mid;
    }

    public static MarkOutPoint PointOf(Trade trade, TimeSpan horizon, decimal packageMid, DateTimeOffset readAt) =>
        new(
            (long)horizon.TotalMilliseconds,
            packageMid,
            trade.Side == ClientSide.Buy ? trade.Price - packageMid : packageMid - trade.Price,
            readAt);
}
