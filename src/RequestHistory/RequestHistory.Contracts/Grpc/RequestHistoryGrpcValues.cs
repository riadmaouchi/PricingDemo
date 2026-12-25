namespace RequestHistory.Contracts.Grpc;

public static class RequestHistoryGrpcValues
{
    private const decimal NanosPerUnit = 1_000_000_000m;

    public static DecimalValue ToDecimalValue(this decimal value)
    {
        var rounded = decimal.Round(value, 9, MidpointRounding.ToEven);
        var units = decimal.ToInt64(decimal.Truncate(rounded));
        return new DecimalValue { Units = units, Nanos = decimal.ToInt32((rounded - units) * NanosPerUnit) };
    }

    public static decimal ToDecimal(this DecimalValue value) => value.Units + (value.Nanos / NanosPerUnit);
}
