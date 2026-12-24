using HttpApiConventions;
using MarketNews.Entities;
using MarketNews.UseCases;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MarketNews.Api;

public static class MarketNewsEndpoints
{
    private const int DefaultDays = 7;
    private const int MostUnderlyings = 50;

    public static IEndpointRouteBuilder MapMarketNewsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/economic-events").WithTags("Market news")
            .MapGet("/", UpcomingEventsAsync)
            .WithName("browseUpcomingEconomicEvents")
            .WithSummary("Browse the economic events of the coming days, the nearest first, at most 92 days ahead, with the kinds that cannot be followed now.")
            .RequireScope(MarketNewsApiScopes.Read);
        endpoints.MapGroup("/venue-announcements").WithTags("Market news")
            .MapGet("/", LatestAnnouncementsAsync)
            .WithName("browseVenueAnnouncements")
            .WithSummary("Browse the announcements of the venues over the last days, newest first, at most 31 days back, for the underlyings asked, with the venues that cannot be read now.")
            .RequireScope(MarketNewsApiScopes.Read);
        return endpoints;
    }

    private static async Task<Results<Ok<EconomicCalendarResponse>, ValidationProblem>> UpcomingEventsAsync(ReadEconomicCalendar calendar, CancellationToken cancellationToken, int days = DefaultDays) =>
        DaysOutOf(EconomicCalendar.LongestHorizon, days) is { } refusal
            ? refusal
            : TypedResults.Ok(EconomicCalendarResponse.Of(await calendar.UpcomingAsync(TimeSpan.FromDays(days), cancellationToken)));

    private static async Task<Results<Ok<VenueNewsResponse>, ValidationProblem>> LatestAnnouncementsAsync(
        ReadVenueNews news,
        CancellationToken cancellationToken,
        string[]? underlying = null,
        int days = DefaultDays)
    {
        if (DaysOutOf(VenueNews.LongestPeriod, days) is { } refusal)
        {
            return refusal;
        }

        if (underlying is { Length: > MostUnderlyings })
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["underlying"] = [$"At most {MostUnderlyings} underlyings are asked at once."] });
        }

        string[] underlyings = [.. (underlying ?? []).Where(symbol => !string.IsNullOrWhiteSpace(symbol)).Select(symbol => symbol.Trim().ToUpperInvariant())];
        return TypedResults.Ok(VenueNewsResponse.Of(await news.LatestAsync(TimeSpan.FromDays(days), underlyings, cancellationToken)));
    }

    private static ValidationProblem? DaysOutOf(TimeSpan longest, int days) =>
        days >= 1 && days <= longest.Days
            ? null
            : TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["days"] = [$"days is between 1 and {longest.Days}."] });
}
