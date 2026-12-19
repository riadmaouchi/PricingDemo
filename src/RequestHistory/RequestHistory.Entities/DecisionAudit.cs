using System.Globalization;

namespace RequestHistory.Entities;

public static class DecisionAudit
{
    public const string Header = "request_id,client_id,strategy,underlying,quantity,requested_at,settled_at,outcome,decided_at,decided_by,kind,detail";

    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r'];

    public static bool IsPeriod(DateTimeOffset from, DateTimeOffset before) => before > from && before - from <= LongestPeriod;

    public static IEnumerable<string> LinesOf(ArchivedRequest request)
    {
        foreach (var decision in request.Decisions)
        {
            yield return LineOf(request, decision.DecidedAt, decision.DecidedBy, decision.Kind, decision.Detail);
        }

        yield return LineOf(request, request.SettledAt, string.Empty, "Settled", SettlementDetailOf(request));
    }

    public static string CellOf(string value)
    {
        var safe = value.Length > 0 && FormulaStarts.Contains(value[0]) ? $"'{value}" : value;
        return safe.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : safe;
    }

    private static string SettlementDetailOf(ArchivedRequest request) =>
        request.Trade is { } trade
            ? string.Create(CultureInfo.InvariantCulture, $"{trade.ClientSide} at {trade.Price} (trade {trade.TradeId})")
            : request.RejectionReason ?? string.Empty;

    private static string LineOf(ArchivedRequest request, DateTimeOffset decidedAt, string decidedBy, string kind, string detail) =>
        string.Join(',', new[]
        {
            request.RequestId.ToString(),
            request.ClientId,
            request.StrategyName,
            request.UnderlyingSymbol,
            request.Quantity.ToString(CultureInfo.InvariantCulture),
            request.RequestedAt.ToString("O", CultureInfo.InvariantCulture),
            request.SettledAt.ToString("O", CultureInfo.InvariantCulture),
            request.Outcome.ToString(),
            decidedAt.ToString("O", CultureInfo.InvariantCulture),
            decidedBy,
            kind,
            detail,
        }.Select(CellOf));
}
