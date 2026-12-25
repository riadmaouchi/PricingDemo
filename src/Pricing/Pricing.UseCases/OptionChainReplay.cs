using Pricing.Entities;

namespace Pricing.UseCases;

public readonly record struct ReplayedOptionQuote(string Venue, VenueOptionTick Tick, VenueForwardQuote? Forward = null);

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
        var revaluation = new RevaluationSchedule(cadence.TimeDecayRevaluation);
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

            if (spot.IndexAt(now) is { } index && index != sheet.LatestSpot)
            {
                sheet.QuoteSpot(index);
                revaluation.MarkChanged();
            }

            foreach (var venueQuotes in optionQuotes.KnownAt(now).GroupBy(quote => quote.Venue, StringComparer.Ordinal))
            {
                if (!quotesByVenue.TryGetValue(venueQuotes.Key, out var venueChain))
                {
                    venueChain = new VenueChainQuotes();
                    quotesByVenue[venueQuotes.Key] = venueChain;
                }

                var quotesMoved = venueChain.Merge(venueQuotes.Select(quote => quote.Tick));
                var forwardMoved = venueQuotes.Aggregate(false, (moved, quote) => venueChain.RecordForward(quote.Forward) || moved);
                if ((quotesMoved || forwardMoved)
                    && sheet.QuoteMarket(
                        venueQuotes.Key,
                        venueChain.LatestQuotedAt,
                        [.. venueChain.Latest.Select(tick => new VenueOptionQuote(tick.Strike, tick.Right, tick.Quote))],
                        venueChain.LatestForward))
                {
                    revaluation.MarkChanged();
                }
            }

            if (!revaluation.IsDueAt(now))
            {
                continue;
            }

            revaluation.RevaluedAt(now);
            if (sheet.Revalue(now) is not null)
            {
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
