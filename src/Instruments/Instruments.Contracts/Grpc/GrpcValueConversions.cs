namespace Instruments.Contracts.Grpc;

public static class GrpcValueConversions
{
    private const decimal NanosPerUnit = 1_000_000_000m;

    public static DecimalValue ToDecimalValue(this decimal value)
    {
        var units = decimal.ToInt64(decimal.Truncate(value));
        var nanos = decimal.ToInt32((value - units) * NanosPerUnit);
        return new DecimalValue { Units = units, Nanos = nanos };
    }

    public static decimal ToDecimal(this DecimalValue value) => value.Units + (value.Nanos / NanosPerUnit);

    public static CalendarDate ToCalendarDate(this DateOnly date) => new() { Year = date.Year, Month = date.Month, Day = date.Day };

    public static DateOnly ToDateOnly(this CalendarDate date) => new(date.Year, date.Month, date.Day);
}
