namespace MarketData.Entities;

public sealed record SimulatedSpotPath(double InitialPrice, double AnnualVolatility, ulong Seed, TimeSpan QuoteInterval)
{
    public const int SmoothingQuotes = 400;

    private const double DaysPerYear = 365.0;
    private const double MinutesPerDay = 24.0 * 60.0;
    private const double WanderMinutes = 10.0;
    private const double WanderYears = WanderMinutes / (MinutesPerDay * DaysPerYear);

    public static ulong SeedOf(int randomSeed, string symbol)
    {
        unchecked
        {
            var hash = 0xCBF29CE484222325UL;
            foreach (var character in symbol)
            {
                hash = (hash ^ character) * 0x100000001B3UL;
            }

            return hash ^ (ulong)randomSeed;
        }
    }

    public DateTimeOffset QuotedInstantOf(DateTimeOffset now) => new(now.UtcTicks - (now.UtcTicks % QuoteInterval.Ticks), TimeSpan.Zero);

    public double PriceAt(DateTimeOffset instant)
    {
        var quoteNumber = QuotedInstantOf(instant).UtcTicks / QuoteInterval.Ticks;
        var shock = 0.0;
        for (var back = 0; back < SmoothingQuotes; back++)
        {
            shock += ShockOf(quoteNumber - back);
        }

        var deviation = AnnualVolatility * Math.Sqrt(WanderYears);
        return InitialPrice * Math.Exp((deviation * shock / Math.Sqrt(SmoothingQuotes)) - (0.5 * deviation * deviation));
    }

    private double ShockOf(long quoteNumber)
    {
        var position = unchecked((ulong)quoteNumber * 2);
        var radius = Math.Sqrt(-2.0 * Math.Log(1.0 - SeededUniformSequence.UniformAt(Seed, position)));
        return radius * Math.Cos(2.0 * Math.PI * SeededUniformSequence.UniformAt(Seed, position + 1));
    }
}
