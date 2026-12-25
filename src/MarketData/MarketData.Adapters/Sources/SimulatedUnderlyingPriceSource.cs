using System.Runtime.CompilerServices;
using Instruments.Contracts.Products;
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
        var paths = simulation.EffectiveUnderlyings.Select(underlying => (underlying.Symbol, Path: simulation.SpotPathOf(underlying), Product: OptionProducts.Of(underlying.Symbol))).ToArray();
        using var timer = new PeriodicTimer(simulation.QuoteInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var now = timeProvider.GetUtcNow();
            foreach (var (symbol, path, _) in paths.Where(path => path.Product.IsOpenAt(now)))
            {
                var quotedAt = path.QuotedInstantOf(now);
                yield return new UnderlyingPriceQuote(symbol, path.PriceAt(quotedAt), quotedAt, SourceName);
            }
        }
    }
}
