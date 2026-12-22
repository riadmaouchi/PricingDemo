namespace MarketData.Entities;

public sealed class SeededUniformSequence(ulong seed)
{
    private const double UnitInterval = 1.0 / (1UL << 53);
    private const ulong Increment = 0x9E3779B97F4A7C15UL;

    private ulong position;

    public double Next() => UniformAt(seed, position++);

    public static double UniformAt(ulong seed, ulong position)
    {
        unchecked
        {
            var mixed = seed + ((position + 1) * Increment);
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
            mixed ^= mixed >> 31;
            return (mixed >> 11) * UnitInterval;
        }
    }
}
