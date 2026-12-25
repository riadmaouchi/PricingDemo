namespace RequestHistory.Entities;

public sealed record ClientMarkOut(string ClientId, long HorizonInMilliseconds, int Trades, decimal DeskMarkOut);

public static class ClientMarkOuts
{
    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    public static IReadOnlyList<ClientMarkOut> Of(IEnumerable<ArchivedRequest> requests, Func<string, decimal> contractMultiplierOf) =>
        [.. requests
            .Where(request => request.Trade is not null)
            .SelectMany(request => (request.MarkOuts ?? []).Select(point => (request.ClientId, point.HorizonInMilliseconds, Amount: point.DeskMarkOutPerPackage * request.Quantity * contractMultiplierOf(request.UnderlyingSymbol))))
            .GroupBy(point => (point.ClientId, point.HorizonInMilliseconds))
            .Select(group => new ClientMarkOut(group.Key.ClientId, group.Key.HorizonInMilliseconds, group.Count(), group.Sum(point => point.Amount)))
            .OrderBy(markOut => markOut.ClientId, StringComparer.Ordinal)
            .ThenBy(markOut => markOut.HorizonInMilliseconds)];
}
