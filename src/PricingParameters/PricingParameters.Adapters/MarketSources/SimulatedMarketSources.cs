using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PricingParameters.UseCases;

namespace PricingParameters.Adapters.MarketSources;

public sealed class SimulatedMarketSourceOptions
{
    public const string SectionName = "MarketSources:Simulated";

    public static readonly IReadOnlyDictionary<string, double> DefaultVolatilities = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["BTC"] = 0.55,
        ["ETH"] = 0.7,
        ["SPX"] = 0.16,
    };

    public bool Enabled { get; set; }

    public double RiskFreeRate { get; set; } = 0.04;

    public Dictionary<string, double> Volatilities { get; set; } = [];

    public IReadOnlyDictionary<string, double> EffectiveVolatilities => Volatilities.Count > 0 ? Volatilities : DefaultVolatilities;
}

public sealed class SimulatedVolatilityIndexSource(IOptions<SimulatedMarketSourceOptions> options) : IImpliedVolatilityIndexSource
{
    public Task<double?> FindCurrentImpliedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult<double?>(options.Value.EffectiveVolatilities.TryGetValue(underlyingSymbol, out var volatility) ? volatility : null);
}

public sealed class SimulatedRiskFreeRateSource(IOptions<SimulatedMarketSourceOptions> options) : IRiskFreeRateSource
{
    public Task<double?> FindCurrentRiskFreeRateAsync(CancellationToken cancellationToken) => Task.FromResult<double?>(options.Value.RiskFreeRate);
}

public sealed class SimulatedDailyMarketSource(IOptions<SimulatedMarketSourceOptions> options, TimeProvider timeProvider) : IDailyMarketSource
{
    public const int DaysSimulated = 1_000;
    private const double FirstPrice = 100;
    private const double DaysPerYear = 365;
    private const double VolatilityGainedPerPriceLost = 1.5;
    private const int DigestBitsBeyondADouble = 11;
    private const double DistinctUniforms = 1UL << 53;

    public Task<IReadOnlyList<DailyMarket>> ListFinishedDaysAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DailyMarket>>(options.Value.EffectiveVolatilities.TryGetValue(underlyingSymbol, out var volatility) ? DaysOf(underlyingSymbol, volatility) : []);

    private DailyMarket[] DaysOf(string underlyingSymbol, double volatility)
    {
        var firstDay = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddDays(-DaysSimulated);
        var price = FirstPrice;
        return
        [
            .. Enumerable.Range(0, DaysSimulated).Select(firstDay.AddDays).Select(day =>
            {
                var change = volatility / Math.Sqrt(DaysPerYear) * StandardMoveOf(underlyingSymbol, day);
                price *= Math.Exp(change);
                return new DailyMarket(day, price, volatility * Math.Exp(-VolatilityGainedPerPriceLost * change));
            }),
        ];
    }

    private static double StandardMoveOf(string underlyingSymbol, DateOnly day)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{underlyingSymbol} {day:yyyy-MM-dd}")));
        var radius = Math.Sqrt(-2 * Math.Log(1 - UniformIn(digest.AsSpan(0, sizeof(ulong)))));
        return radius * Math.Cos(2 * Math.PI * UniformIn(digest.AsSpan(sizeof(ulong), sizeof(ulong))));
    }

    private static double UniformIn(ReadOnlySpan<byte> digest) => (BinaryPrimitives.ReadUInt64BigEndian(digest) >> DigestBitsBeyondADouble) / DistinctUniforms;
}
