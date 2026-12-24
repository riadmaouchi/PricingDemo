using Pricing.UseCases;

namespace Pricing.Grains.Tests;

public sealed class ExpiryScheduleForTests : IOptionExpirySchedule
{
    public const string UnderlyingExpiringAtTheClose = "EXPIRESATTHECLOSE";
    public static readonly TimeSpan Close = TimeSpan.FromHours(21);

    public DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate) =>
        new DateTimeOffset(expiryDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
        + (underlyingSymbol == UnderlyingExpiringAtTheClose ? Close : TimeSpan.FromHours(8));
}
