using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketNews.Contracts.Grpc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Quoting.Adapters;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

public sealed class EconomicEventScheduleTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 13, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Release = Now.AddMinutes(30);

    private readonly FakeTimeProvider clock = new(Now);

    private sealed class CalendarAnswering : EconomicCalendarService.EconomicCalendarServiceClient
    {
        private readonly Lock reading = new();
        private readonly List<ListScheduledEventsRequest> requests = [];
        private TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public DateTimeOffset[]? Events { get; set; }

        public override AsyncUnaryCall<ListScheduledEventsResponse> ListScheduledEventsAsync(ListScheduledEventsRequest request, CallOptions options)
        {
            lock (reading)
            {
                requests.Add(request);
                asked.TrySetResult();
                asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            if (Events is not { } events)
            {
                throw new RpcException(new Status(StatusCode.Unavailable, "The market news are out of reach."));
            }

            var response = new ListScheduledEventsResponse { Events = { events.Select(at => new ScheduledEvent { Kind = "Inflation", ScheduledAt = Timestamp.FromDateTimeOffset(at) }) } };
            return new AsyncUnaryCall<ListScheduledEventsResponse>(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
        }

        public async Task<ListScheduledEventsRequest> RequestAsync(int number)
        {
            while (true)
            {
                Task next;
                lock (reading)
                {
                    if (requests.Count >= number)
                    {
                        return requests[number - 1];
                    }

                    next = asked.Task;
                }

                await next.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            }
        }
    }

    private async Task<ListScheduledEventsRequest> AskedAgainAfterAsync(CalendarAnswering calendar, int number, TimeSpan delay)
    {
        var request = calendar.RequestAsync(number);
        while (!request.IsCompleted)
        {
            clock.Advance(delay);
            await Task.WhenAny(request, Task.Delay(TimeSpan.FromMilliseconds(20), TestClock.Current, TestContext.Current.CancellationToken));
        }

        return await request;
    }

    [Fact]
    public async Task The_events_of_the_last_two_hours_and_the_next_two_days_are_read_then_read_again()
    {
        var calendar = new CalendarAnswering { Events = [Release] };
        using var schedule = new EconomicEventScheduleOfTheMarketNews(calendar, clock, NullLogger<EconomicEventScheduleOfTheMarketNews>.Instance);
        await schedule.StartAsync(TestContext.Current.CancellationToken);

        var first = await calendar.RequestAsync(1);
        await AskedAgainAfterAsync(calendar, 2, EconomicEventScheduleOfTheMarketNews.ReadingInterval);

        first.From.ToDateTimeOffset().ShouldBe(Now - EconomicEventWindow.Longest);
        first.Before.ToDateTimeOffset().ShouldBe(Now.AddDays(2));
        schedule.ScheduledEvents.ShouldBe([Release]);
        await schedule.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_calendar_that_stops_answering_leaves_the_events_already_known()
    {
        var calendar = new CalendarAnswering { Events = [Release] };
        using var schedule = new EconomicEventScheduleOfTheMarketNews(calendar, clock, NullLogger<EconomicEventScheduleOfTheMarketNews>.Instance);
        await schedule.StartAsync(TestContext.Current.CancellationToken);
        await AskedAgainAfterAsync(calendar, 2, EconomicEventScheduleOfTheMarketNews.ReadingInterval);

        calendar.Events = null;
        await AskedAgainAfterAsync(calendar, 5, EconomicEventScheduleOfTheMarketNews.ReadingInterval);

        schedule.ScheduledEvents.ShouldBe([Release]);
        schedule.ExecuteTask!.IsCompleted.ShouldBeFalse();
        await schedule.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Without_market_news_nothing_is_scheduled()
    {
        using var schedule = new EconomicEventScheduleOfTheMarketNews(null, clock, NullLogger<EconomicEventScheduleOfTheMarketNews>.Instance);

        await schedule.StartAsync(TestContext.Current.CancellationToken);
        await schedule.ExecuteTask!;

        schedule.ScheduledEvents.ShouldBeEmpty();
    }
}
