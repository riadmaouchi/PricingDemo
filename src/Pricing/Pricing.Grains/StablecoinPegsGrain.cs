using Orleans.Concurrency;
using Pricing.Contracts;
using Pricing.Entities;

namespace Pricing.Grains;

[StatelessWorker]
public sealed class StablecoinPegsGrain : Grain, IStablecoinPegsGrain
{
    public Task<StablecoinPegReading[]> DescribePegsAsync() =>
        Task.WhenAll(StablecoinPeg.Followed.Select(async followed =>
        {
            var token = DollarPriceOfAsync(followed.Token);
            var reference = DollarPriceOfAsync(followed.ReferenceCurrency);
            var peg = StablecoinPeg.Of(followed.Token, followed.ReferenceCurrency, await token, await reference);
            return new StablecoinPegReading(peg.Token, peg.ReferenceCurrency, peg.PriceInReference, peg.Deviation, peg.QuotedAt, peg.Status.ToString());
        }));

    private async Task<SpotQuote?> DollarPriceOfAsync(string currency)
    {
        if (currency == StablecoinPeg.Dollar)
        {
            return new SpotQuote(1, DateTimeOffset.MaxValue);
        }

        return await GrainFactory.GetGrain<IUnderlyingGrain>(currency).DescribeCompositeSpotWithinAsync(StablecoinBasis.Staleness) is { } spot
            ? new SpotQuote(spot.Price, spot.QuotedAt)
            : null;
    }
}
