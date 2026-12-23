using Pricing.Entities;

namespace Pricing.UseCases;

public readonly record struct ReplayedOptionQuote(string Venue, VenueOptionTick Tick);

public sealed record RecordedChainMarket(
    IReadOnlyList<VenueSpotQuote> Spot,
    IReadOnlyList<VenueSpotQuote> Stablecoin,
    IReadOnlyList<ReplayedOptionQuote> Options);

public sealed record ReplayCadence(
    TimeSpan Revaluation,
    TimeSpan TimeDecayRevaluation,
    TimeSpan StablecoinBasisRefresh,
    TimeSpan VenueSpotStaleness,
    TimeSpan SpotStaleness,
    TimeSpan VenueOptionQuoteStaleness);

public sealed class OptionChainReplay(OptionChain chain, UnderlyingPricingParameters pricingParameters, ReplayCadence cadence)
{
    public static readonly TimeSpan OptionSampleLength = TimeSpan.FromSeconds(1);

    public IEnumerable<OptionChainPricingSheet> Replay(RecordedChainMarket market, DateTimeOffset from, DateTimeOffset before)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(cadence.Revaluation, TimeSpan.Zero);
        return ReplayInTimeOrder(market, from, before);
    }

    private IEnumerable<OptionChainPricingSheet> ReplayInTimeOrder(RecordedChainMarket market, DateTimeOffset from, DateTimeOffset before)
    {
        var sheet = new OptionChainPricingSheet(chain, pricingParameters.ForExpiry(chain.Key.ExpiryDate), cadence.SpotStaleness, cadence.VenueOptionQuoteStaleness);
        var spot = new CompositeSpot(cadence.VenueSpotStaleness);
        var stablecoin = new CompositeSpot(cadence.VenueSpotStaleness);
        var quotesByVenue = new SortedDictionary<string, VenueChainQuotes>(StringComparer.Ordinal);
        var spotTicks = new RecordedSequence<VenueSpotQuote>(market.Spot.OrderBy(tick => tick.QuotedAt).ThenBy(tick => tick.Venue, StringComparer.Ordinal), tick => tick.QuotedAt);
        var stablecoinTicks = new RecordedSequence<VenueSpotQuote>(market.Stablecoin.OrderBy(tick => tick.QuotedAt).ThenBy(tick => tick.Venue, StringComparer.Ordinal), tick => tick.QuotedAt);
        var optionQuotes = new RecordedSequence<ReplayedOptionQuote>(
            market.Options.OrderBy(quote => quote.Tick.QuotedAt).ThenBy(quote => quote.Venue, StringComparer.Ordinal).ThenBy(quote => quote.Tick.VenueSymbol, StringComparer.Ordinal),
            quote => quote.Tick.QuotedAt + OptionSampleLength);
        DateTimeOffset? lastRevaluedAt = null;
        DateTimeOffset? basisRefreshedAt = null;

        for (var now = from; now < before; now += cadence.Revaluation)
        {
            foreach (var tick in stablecoinTicks.KnownAt(now))
            {
                stablecoin.Record(tick);
            }

            if (basisRefreshedAt is not { } refreshedAt || now - refreshedAt >= cadence.StablecoinBasisRefresh)
            {
                basisRefreshedAt = now;
                if (stablecoin.IndexAt(now) is { } basis)
                {
                    spot.ApplyBasis(new StablecoinBasis(basis.Price, basis.QuotedAt));
                }
            }

            foreach (var tick in spotTicks.KnownAt(now))
            {
                spot.Record(tick);
            }

            var hasChanged = false;
            if (spot.IndexAt(now) is { } index && index != sheet.LatestSpot)
            {
                sheet.QuoteSpot(index);
                hasChanged = true;
            }

            foreach (var venueQuotes in optionQuotes.KnownAt(now).GroupBy(quote => quote.Venue, StringComparer.Ordinal))
            {
                if (!quotesByVenue.TryGetValue(venueQuotes.Key, out var venueChain))
                {
                    venueChain = new VenueChainQuotes();
                    quotesByVenue[venueQuotes.Key] = venueChain;
                }

                if (venueChain.Merge(venueQuotes.Select(quote => quote.Tick)))
                {
                    hasChanged |= sheet.QuoteMarket(
                        venueQuotes.Key,
                        venueChain.LatestQuotedAt,
                        [.. venueChain.Latest.Select(tick => new VenueOptionQuote(tick.Strike, tick.Right, tick.Quote))]);
                }
            }

            var isRevaluationDue = hasChanged || lastRevaluedAt is not { } revaluedAt || now - revaluedAt >= cadence.TimeDecayRevaluation;
            if (isRevaluationDue && sheet.Revalue(now) is not null)
            {
                lastRevaluedAt = now;
                yield return sheet;
            }
        }
    }

    private sealed class RecordedSequence<T>(IEnumerable<T> inTimeOrder, Func<T, DateTimeOffset> knownFrom)
    {
        private readonly T[] entries = [.. inTimeOrder];
        private int next;

        public ArraySegment<T> KnownAt(DateTimeOffset now)
        {
            var first = next;
            while (next < entries.Length && knownFrom(entries[next]) <= now)
            {
                next++;
            }

            return new ArraySegment<T>(entries, first, next - first);
        }
    }
}
