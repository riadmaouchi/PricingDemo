namespace Pricing.Entities;

public readonly record struct SpotSample(DateTimeOffset SampledAt, double Price);

public sealed class SpotHistory
{
    public static readonly TimeSpan SampleInterval = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Span = TimeSpan.FromHours(24);

    private readonly SortedList<DateTimeOffset, double> pricesBySample = [];

    public SpotHistory(IEnumerable<SpotSample> samples)
    {
        foreach (var sample in samples)
        {
            pricesBySample.TryAdd(SampleTimeOf(sample.SampledAt), sample.Price);
        }
    }

    public static DateTimeOffset SampleTimeOf(DateTimeOffset instant) =>
        new(instant.UtcTicks - instant.UtcTicks % SampleInterval.Ticks, TimeSpan.Zero);

    public bool Record(double price, DateTimeOffset now)
    {
        if (!double.IsFinite(price) || price <= 0)
        {
            return false;
        }

        var forgotten = ForgetBefore(now - Span - SampleInterval);
        return pricesBySample.TryAdd(SampleTimeOf(now), price) || forgotten;
    }

    public IReadOnlyList<SpotSample> SamplesAt(DateTimeOffset now) =>
        [.. pricesBySample.Where(sample => sample.Key >= now - Span && sample.Key <= now).Select(sample => new SpotSample(sample.Key, sample.Value))];

    public double? PriceADayBefore(DateTimeOffset now)
    {
        var aDayBefore = SampleTimeOf(now - Span);
        return pricesBySample.TryGetValue(aDayBefore, out var price) ? price : null;
    }

    private bool ForgetBefore(DateTimeOffset oldest)
    {
        var forgotten = false;
        while (pricesBySample.Count > 0 && pricesBySample.Keys[0] < oldest)
        {
            pricesBySample.RemoveAt(0);
            forgotten = true;
        }

        return forgotten;
    }
}
