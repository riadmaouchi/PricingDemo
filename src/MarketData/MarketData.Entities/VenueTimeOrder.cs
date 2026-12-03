namespace MarketData.Entities;

public static class VenueTimeOrder
{
    public static readonly TimeSpan SameInstantStep = TimeSpan.FromTicks(1);

    public static DateTimeOffset? PublishedTimeOf(DateTimeOffset incomingVenueTime, bool isSameMarket, DateTimeOffset keptVenueTime, DateTimeOffset keptPublishedTime)
    {
        if (incomingVenueTime < keptVenueTime || (incomingVenueTime == keptVenueTime && isSameMarket))
        {
            return null;
        }

        return Later(incomingVenueTime, keptPublishedTime + SameInstantStep);
    }

    public static DateTimeOffset Later(DateTimeOffset first, DateTimeOffset second) => new(Math.Max(first.UtcTicks, second.UtcTicks), TimeSpan.Zero);
}
