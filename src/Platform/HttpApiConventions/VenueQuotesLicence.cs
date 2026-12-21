using Microsoft.AspNetCore.Http;

namespace HttpApiConventions;

public static class VenueQuotesLicence
{
    public const string HeaderName = "X-Venue-Quotes-Shown";
    public const string Shown = "true";

    public static bool IsShownTo(HttpRequest request) => request.Headers[HeaderName] == Shown;
}
