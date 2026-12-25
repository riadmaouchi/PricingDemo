namespace Instruments.Contracts.Products;

public interface ITradingCalendar
{
    TimeOnly Opens { get; }

    TimeOnly Closes { get; }

    TimeOnly ClosesOnShortDays { get; }

    bool IsTradingDay(DateOnly date);

    bool IsShortDay(DateOnly date);
}
