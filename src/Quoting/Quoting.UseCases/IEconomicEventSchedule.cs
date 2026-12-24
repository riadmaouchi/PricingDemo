namespace Quoting.UseCases;

public interface IEconomicEventSchedule
{
    IReadOnlyList<DateTimeOffset> ScheduledEvents { get; }
}
