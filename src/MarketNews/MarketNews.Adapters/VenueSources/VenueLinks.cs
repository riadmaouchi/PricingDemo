namespace MarketNews.Adapters.VenueSources;

public static class VenueLinks
{
    public static Uri? On(string site, string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var link)
        && link.Scheme == Uri.UriSchemeHttps
        && (link.Host == site || link.Host.EndsWith("." + site, StringComparison.Ordinal))
            ? link
            : null;

    public static string PageOf(Uri link) => link.Segments[^1].TrimEnd('/');
}
