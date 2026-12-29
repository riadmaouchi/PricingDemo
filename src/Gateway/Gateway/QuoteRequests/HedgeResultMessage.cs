using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record HedgeResultMessage(string? Result, string[] UnderlyingsNotMeasured)
{
    public static HedgeResultMessage Of(HedgeResultLine[]? lines)
    {
        string[] notMeasured = [.. (lines ?? []).Where(line => line.Result is null).Select(line => line.UnderlyingSymbol)];
        var result = lines is null || notMeasured.Length > 0 ? null : lines.Sum(line => line.Result);
        return new HedgeResultMessage(result.ToWire(), notMeasured);
    }
}
