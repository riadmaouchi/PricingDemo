using HttpApiConventions;

namespace MarketNews.Api;

public static class MarketNewsApiScopes
{
    public static readonly ApiScope Read = new("market-news.read", "Read the economic calendar and the announcements of the venues.");

    public static readonly IReadOnlyList<ApiScope> All = [Read];
}
