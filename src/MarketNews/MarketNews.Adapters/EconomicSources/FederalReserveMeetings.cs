using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Adapters.EconomicSources;

public sealed partial class FederalReserveMeetings(HttpClient httpClient) : IEconomicEventSource
{
    public const string SourceName = "federal-reserve";

    public static readonly Uri BaseAddress = new("https://www.federalreserve.gov/");

    private const string MeetingWithoutADecision = "Strategy Meeting";

    private static readonly TimeOnly DecisionTime = new(14, 0);
    private static readonly TimeOnly PressConferenceTime = new(14, 30);
    private static readonly string[] MonthFormats = ["MMMM", "MMM"];

    public string Name => SourceName;

    public IReadOnlyList<EconomicEventKind> Kinds { get; } = [EconomicEventKind.CentralBankDecision, EconomicEventKind.CentralBankPressConference];

    public Task<IReadOnlyList<EconomicEvent>?> AnnouncedEventsAsync(CancellationToken cancellationToken) =>
        EconomicSourceResponses.ReadOrNothingAsync(
            async () => EventsIn(await httpClient.GetStringAsync("monetarypolicy/fomccalendars.htm", cancellationToken)),
            cancellationToken);

    public static IReadOnlyList<EconomicEvent> EventsIn(string page) =>
    [
        .. new HtmlParser().ParseDocument(page)
            .QuerySelectorAll(".panel")
            .SelectMany(MeetingsOfTheYear)
            .SelectMany(lastDay => new[]
            {
                new EconomicEvent(EconomicEventKind.CentralBankDecision, WashingtonTime.At(lastDay, DecisionTime), SourceName),
                new EconomicEvent(EconomicEventKind.CentralBankPressConference, WashingtonTime.At(lastDay, PressConferenceTime), SourceName),
            }),
    ];

    private static IEnumerable<DateOnly> MeetingsOfTheYear(IElement panel)
    {
        if (YearOfTheMeetings().Match(panel.QuerySelector(".panel-heading")?.TextContent ?? string.Empty) is not { Success: true } heading)
        {
            yield break;
        }

        var year = int.Parse(heading.Groups["year"].Value, CultureInfo.InvariantCulture);
        foreach (var meeting in panel.QuerySelectorAll(".fomc-meeting").Where(meeting => !meeting.TextContent.Contains(MeetingWithoutADecision, StringComparison.OrdinalIgnoreCase)))
        {
            if (LastDayOf(year, TextOf(meeting, ".fomc-meeting__month"), TextOf(meeting, ".fomc-meeting__date")) is { } lastDay)
            {
                yield return lastDay;
            }
        }
    }

    private static string TextOf(IElement meeting, string selector) => meeting.QuerySelector(selector)?.TextContent.Trim() ?? string.Empty;

    private static DateOnly? LastDayOf(int year, string months, string days)
    {
        if (DaysOfAMeeting().Match(days) is not { Success: true } match
            || !DateTime.TryParseExact(months.Split('/')[^1], MonthFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
        {
            return null;
        }

        var lastDay = int.Parse(match.Groups["last"].Value, CultureInfo.InvariantCulture);
        return lastDay >= 1 && lastDay <= DateTime.DaysInMonth(year, month.Month) ? new DateOnly(year, month.Month, lastDay) : null;
    }

    [GeneratedRegex(@"^\s*(?<year>\d{4}) FOMC Meetings", RegexOptions.ExplicitCapture)]
    private static partial Regex YearOfTheMeetings();

    [GeneratedRegex(@"^\d{1,2}-(?<last>\d{1,2})\*?$", RegexOptions.ExplicitCapture)]
    private static partial Regex DaysOfAMeeting();
}
