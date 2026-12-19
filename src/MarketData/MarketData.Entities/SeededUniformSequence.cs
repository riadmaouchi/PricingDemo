namespace MarketData.Entities;

public sealed class SeededUniformSequence(ulong seed)
{
    private const double UnitInterval = 1.0 / (1UL << 53);

    private ulong state = seed;

    public double Next()
    {
        unchecked
        {
            state += 0x9E3779B97F4A7C15UL;
            var mixed = state;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
            mixed ^= mixed >> 31;
            return (mixed >> 11) * UnitInterval;
        }
    }
}
