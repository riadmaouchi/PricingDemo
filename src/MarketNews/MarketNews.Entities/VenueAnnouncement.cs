using System.Text.RegularExpressions;

namespace MarketNews.Entities;

public enum VenueAnnouncementKind
{
    Maintenance,
    Incident,
    Delisting,
    ContractChange,
}

public sealed partial record VenueAnnouncement(string Venue, string SourceId, VenueAnnouncementKind Kind, string Title, Uri? Link, DateTimeOffset PublishedAt)
{
    public const int LongestTitle = 300;

    private static readonly string[] QuoteCurrencies = ["USD", "USDT", "USDC", "EUR"];

    public static VenueAnnouncement? Of(string venue, string sourceId, string title, Uri? link, DateTimeOffset publishedAt)
    {
        var plainTitle = LeadingSymbols().Replace(title, string.Empty).Trim();
        return KindOf(plainTitle) is { } kind
            ? new VenueAnnouncement(venue, sourceId, kind, plainTitle[..Math.Min(plainTitle.Length, LongestTitle)], link, publishedAt)
            : null;
    }

    public bool Concerns(IReadOnlyCollection<string> underlyings) =>
        underlyings.Count == 0
        || Kind is VenueAnnouncementKind.Maintenance or VenueAnnouncementKind.Incident
        || Words().Matches(Title).Any(word => underlyings.Any(underlying => Names(word.Value, underlying)));

    private static bool Names(string word, string underlying) =>
        word.StartsWith(underlying, StringComparison.Ordinal)
        && (word.Length == underlying.Length || QuoteCurrencies.Contains(word[underlying.Length..]));

    private static VenueAnnouncementKind? KindOf(string title) => title switch
    {
        _ when IncidentTerms().IsMatch(title) => VenueAnnouncementKind.Incident,
        _ when DelistingTerms().IsMatch(title) => VenueAnnouncementKind.Delisting,
        _ when MaintenanceTerms().IsMatch(title) => VenueAnnouncementKind.Maintenance,
        _ when ContractTerms().IsMatch(title) => VenueAnnouncementKind.ContractChange,
        _ => null,
    };

    [GeneratedRegex(@"^[^\p{L}\p{N}]+")]
    private static partial Regex LeadingSymbols();

    [GeneratedRegex("[A-Z0-9]+")]
    private static partial Regex Words();

    [GeneratedRegex(@"\b(outage|incident|disruption|postmortem)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IncidentTerms();

    [GeneratedRegex(@"\b(delist|discontinu)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DelistingTerms();

    [GeneratedRegex(@"\bmaintenance\b(?! margin)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MaintenanceTerms();

    [GeneratedRegex(@"\b(tick size|spec update|split|margin|expiry|options)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ContractTerms();
}
