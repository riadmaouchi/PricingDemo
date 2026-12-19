using System.Diagnostics.Metrics;

namespace Positions.Adapters;

public sealed class PositionsMetrics
{
    public const string MeterName = "Positions.Booking";

    private readonly Histogram<double> bookingDelay;

    public PositionsMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        bookingDelay = meter.CreateHistogram<double>("positions.booking.delay", "s", "Time from the execution of a trade to its booking into the desk positions");
    }

    public void RecordBookingDelay(TimeSpan delay) => bookingDelay.Record(Math.Max(0, delay.TotalSeconds));
}
