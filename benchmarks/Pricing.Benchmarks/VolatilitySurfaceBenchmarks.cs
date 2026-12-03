using BenchmarkDotNet.Attributes;
using Pricing.Entities;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class VolatilitySurfaceBenchmarks
{
    private const int StrikesPerExpiry = 50;
    private CalibratedExpiry[] expiries = [];

    [Params(4, 12)]
    public int ExpiryCount { get; set; }

    [GlobalSetup]
    public void QuoteEveryExpiryOfAnUnderlying()
    {
        var market = new VolatilitySurface([.. Enumerable.Range(1, ExpiryCount).Select(index => new SurfaceSlice(index * 0.08, 0.25 * index * 0.08, -0.2 - (0.02 * index), 0.05 * index))], 0);
        expiries =
        [
            .. Enumerable.Range(1, ExpiryCount).Select(index =>
            {
                var years = index * 0.08;
                const double forward = 60_000;
                SmileObservation[] observations =
                [
                    .. Enumerable.Range(-StrikesPerExpiry / 2, StrikesPerExpiry)
                        .Select(step => forward * Math.Exp(step * 0.03))
                        .Select(strike => new SmileObservation(strike, market.VolatilityAt(strike, forward, years), 1)),
                ];
                return new CalibratedExpiry(years, forward, market.TotalVarianceAt(0, years), observations);
            }),
        ];
    }

    [Benchmark]
    public VolatilitySurface? CalibrateTheSurfaceOfAnUnderlying() => SurfaceCalibration.Fit(expiries);
}
