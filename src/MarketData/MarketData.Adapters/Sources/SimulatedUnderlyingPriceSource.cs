using System.Runtime.CompilerServices;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources;

public sealed class SimulatedUnderlyingPriceSource(IOptions<SimulatedPriceSourceOptions> options, TimeProvider timeProvider) : IUnderlyingPriceSource
{
    public const string SourceName = "simulation";

    public async IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var simulation = options.Value;
        var shockGenerator = new StandardNormalShockGenerator(new SeededUniformSequence(unchecked((ulong)simulation.RandomSeed)));
        var prices = simulation.EffectiveUnderlyings.Select(underlying => underlying.InitialPrice).ToArray();
        using var timer = new PeriodicTimer(simulation.QuoteInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var quotedAt = timeProvider.GetUtcNow();
            for (var index = 0; index < prices.Length; index++)
            {
                var underlying = simulation.EffectiveUnderlyings[index];
                prices[index] = GeometricBrownianMotion.NextPrice(
                    prices[index],
                    underlying.AnnualDrift,
                    underlying.AnnualVolatility,
                    simulation.QuoteInterval,
                    shockGenerator.NextShock());
                yield return new UnderlyingPriceQuote(underlying.Symbol, prices[index], quotedAt, SourceName);
            }
        }
    }
}
