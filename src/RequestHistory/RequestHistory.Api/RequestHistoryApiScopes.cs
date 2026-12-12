using HttpApiConventions;

namespace RequestHistory.Api;

public static class RequestHistoryApiScopes
{
    public static readonly ApiScope Read = new("request-history.read", "Read the requests for stream the desk settled, with their decisions and outcome.");

    public static readonly IReadOnlyList<ApiScope> All = [Read];
}
