using Google.Protobuf.WellKnownTypes;
using MarketNews.Contracts.Grpc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed partial class EconomicEventScheduleOfTheMarketNews(
    EconomicCalendarService.EconomicCalendarServiceClient? calendar,
    TimeProvider timeProvider,
    ILogger<EconomicEventScheduleOfTheMarketNews> logger) : BackgroundService, IEconomicEventSchedule
{
    public static readonly TimeSpan ReadingInterval = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Horizon = TimeSpan.FromDays(2);
    private static readonly TimeSpan CallDeadline = TimeSpan.FromSeconds(10);

    private volatile IReadOnlyList<DateTimeOffset> scheduledEvents = [];

    public IReadOnlyList<DateTimeOffset> ScheduledEvents => scheduledEvents;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (calendar is null)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var isRead = await ReadAsync(calendar, stoppingToken);
            await Task.Delay(isRead ? ReadingInterval : RetryDelay, timeProvider, stoppingToken);
        }
    }

    private async Task<bool> ReadAsync(EconomicCalendarService.EconomicCalendarServiceClient news, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        try
        {
            using var deadline = new CancellationTokenSource(CallDeadline, timeProvider);
            using var call = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
            var response = await news.ListScheduledEventsAsync(
                new ListScheduledEventsRequest { From = Timestamp.FromDateTimeOffset(now - EconomicEventWindow.Longest), Before = Timestamp.FromDateTimeOffset(now + Horizon) },
                cancellationToken: call.Token);
            scheduledEvents = [.. response.Events.Select(planned => planned.ScheduledAt.ToDateTimeOffset())];
            return true;
        }
        catch (Exception unread) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnread(unread);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The economic calendar could not be read; prices widen around the events already known only")]
    private partial void LogUnread(Exception exception);
}
