using NodaTime;

namespace MarketNews.Adapters.EconomicSources;

public static class WashingtonTime
{
    private static readonly DateTimeZone Zone = DateTimeZoneProviders.Tzdb["America/New_York"];

    public static DateTimeOffset At(DateOnly day, TimeOnly time) =>
        LocalDateTime.FromDateTime(day.ToDateTime(time)).InZoneLeniently(Zone).ToInstant().ToDateTimeOffset();
}
