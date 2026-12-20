using Pricing.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed record HedgeFill(decimal Price, string Venue, DateTimeOffset ExecutedAt);

public interface IHedgeVenue
{
    Task<HedgeFill?> ExecuteAsync(string underlyingSymbol, HedgeSide side, decimal units);
}

public sealed class SimulatedHedgeVenue(IGrainFactory grains, TimeProvider timeProvider) : IHedgeVenue
{
    public const string Name = "simulated";

    public async Task<HedgeFill?> ExecuteAsync(string underlyingSymbol, HedgeSide side, decimal units) =>
        await grains.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant()).DescribeCompositeSpotAsync() is { Price: var price } && double.IsFinite(price) && price > 0
            ? new HedgeFill(decimal.Round((decimal)price, 8), Name, timeProvider.GetUtcNow())
            : null;
}
