using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record HedgeResultOfUnderlyingMessage(string UnderlyingSymbol, string? Result);

public sealed record HedgeResultMessage(string? Result, string[] UnderlyingsNotMeasured, HedgeResultOfUnderlyingMessage[]? Underlyings)
{
    public static HedgeResultMessage Of(HedgeResultLine[]? lines)
    {
        string[] notMeasured = [.. (lines ?? []).Where(line => line.Result is null).Select(line => line.UnderlyingSymbol)];
        var result = lines is null || notMeasured.Length > 0 ? null : lines.Sum(line => line.Result);
        HedgeResultOfUnderlyingMessage[]? underlyings = lines is null ? null : [.. lines.Select(line => new HedgeResultOfUnderlyingMessage(line.UnderlyingSymbol, line.Result.ToWire()))];
        return new HedgeResultMessage(result.ToWire(), notMeasured, underlyings);
    }
}
