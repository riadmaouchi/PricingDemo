using NodaTime;

namespace Instruments.Contracts.Products;

public sealed record OptionProduct(TimeOnly ExpiryTime, string TimeZone, ITradingCalendar? Calendar = null, decimal? FollowedStrikeStep = null, decimal ContractMultiplier = 1m)
{
    public bool Follows(decimal strike) => FollowedStrikeStep is not { } step || strike % step == 0;

    public DateTimeOffset ExpiresAt(DateOnly expiryDate) =>
        LocalDateTime.FromDateTime(expiryDate.ToDateTime(ExpiryTimeOn(expiryDate)))
            .InZoneLeniently(DateTimeZoneProviders.Tzdb[TimeZone])
            .ToInstant()
            .ToDateTimeOffset();

    public TimeOnly ExpiryTimeOn(DateOnly expiryDate) =>
        Calendar is { } calendar && calendar.IsShortDay(expiryDate) ? calendar.ClosesOnShortDays : ExpiryTime;

    public bool IsOpenAt(DateTimeOffset instant)
    {
        if (Calendar is not { } calendar)
        {
            return true;
        }

        var local = Instant.FromDateTimeOffset(instant).InZone(DateTimeZoneProviders.Tzdb[TimeZone]).LocalDateTime.ToDateTimeUnspecified();
        var (date, time) = (DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));
        return calendar.IsTradingDay(date) && time >= calendar.Opens && time < (calendar.IsShortDay(date) ? calendar.ClosesOnShortDays : calendar.Closes);
    }

    public DateOnly LastTradingDayUpTo(DateOnly date)
    {
        while (Calendar is { } calendar && !calendar.IsTradingDay(date))
        {
            date = date.AddDays(-1);
        }

        return date;
    }

    public DateOnly FirstTradingDayAfter(DateOnly date)
    {
        do
        {
            date = date.AddDays(1);
        }
        while (Calendar is { } calendar && !calendar.IsTradingDay(date));

        return date;
    }

    public IReadOnlyList<DateOnly> WeeklyExpiriesAfter(DateOnly date, int count)
    {
        var daysToFriday = ((int)DayOfWeek.Friday - (int)date.DayOfWeek + 7) % 7;
        return [.. Enumerable.Range(0, count + 1)
            .Select(week => LastTradingDayUpTo(date.AddDays(daysToFriday + (7 * week))))
            .Where(expiry => expiry > date)
            .Take(count)];
    }
}
