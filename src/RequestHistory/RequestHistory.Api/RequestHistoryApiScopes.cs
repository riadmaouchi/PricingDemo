using HttpApiConventions;

namespace RequestHistory.Api;

public static class RequestHistoryApiScopes
{
    public static readonly ApiScope Read = new("request-history.read", "Read the requests for stream the desk settled, with their decisions and outcome.");

    public static readonly ApiScope ReadOwn = new("request-history.read-own", "Read the requests for stream the signed-in client made, with their outcome and trade, never the decisions of the desk.") { IsOpenToClients = true };

    public static readonly IReadOnlyList<ApiScope> All = [Read, ReadOwn];
}
