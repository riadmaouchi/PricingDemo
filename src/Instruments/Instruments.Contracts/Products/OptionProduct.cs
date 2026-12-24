using NodaTime;

namespace Instruments.Contracts.Products;

public sealed record OptionProduct(TimeOnly ExpiryTime, string TimeZone)
{
    public DateTimeOffset ExpiresAt(DateOnly expiryDate) =>
        LocalDateTime.FromDateTime(expiryDate.ToDateTime(ExpiryTime))
            .InZoneLeniently(DateTimeZoneProviders.Tzdb[TimeZone])
            .ToInstant()
            .ToDateTimeOffset();
}
