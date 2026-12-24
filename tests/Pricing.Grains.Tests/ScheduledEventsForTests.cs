using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class ScheduledEventsForTests : IEconomicEventSchedule
{
    public static readonly ScheduledEventsForTests Shared = new();

    private volatile IReadOnlyList<DateTimeOffset> scheduledEvents = [];

    public IReadOnlyList<DateTimeOffset> ScheduledEvents => scheduledEvents;

    public void Schedule(params DateTimeOffset[] events) => scheduledEvents = events;
}
