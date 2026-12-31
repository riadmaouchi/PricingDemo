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
        var replayed = new ReplayedChain(chain, pricingParameters, cadence, market);
        for (var now = from; now < before; now += cadence.Revaluation)
        {
            replayed.FollowStablecoin(now);
            replayed.FollowSpot(now);
            replayed.FollowOptions(now);
            if (replayed.RevaluedAt(now) is { } sheet)
            {
                yield return sheet;
            }
        }
    }

    private sealed class ReplayedChain(OptionChain chain, UnderlyingPricingParameters pricingParameters, ReplayCadence cadence, RecordedChainMarket market)
    {
        private readonly OptionChainPricingSheet sheet = new(chain, pricingParameters.ForExpiry(chain.Key.ExpiryDate), cadence.SpotStaleness, cadence.VenueOptionQuoteStaleness);
        private readonly CompositeSpot spot = new(cadence.VenueSpotStaleness);
        private readonly CompositeSpot stablecoin = new(cadence.VenueSpotStaleness);
        private readonly SortedDictionary<string, VenueChainQuotes> quotesByVenue = new(StringComparer.Ordinal);
        private readonly RecordedSequence<VenueSpotQuote> spotTicks = new(market.Spot.OrderBy(tick => tick.QuotedAt), tick => tick.QuotedAt);
        private readonly RecordedSequence<VenueSpotQuote> stablecoinTicks = new(market.Stablecoin.OrderBy(tick => tick.QuotedAt), tick => tick.QuotedAt);
        private readonly RecordedSequence<ReplayedOptionQuote> optionQuotes = new(
            market.Options.OrderBy(quote => quote.Tick.QuotedAt).ThenBy(quote => quote.Venue, StringComparer.Ordinal).ThenBy(quote => quote.Tick.VenueSymbol, StringComparer.Ordinal),
            quote => quote.Tick.QuotedAt + OptionSampleLength);
        private readonly RevaluationSchedule revaluation = new(cadence.TimeDecayRevaluation);
        private readonly TimeSpan basisRefresh = cadence.StablecoinBasisRefresh;
        private DateTimeOffset? basisRefreshedAt;

        public void FollowStablecoin(DateTimeOffset now)
        {
            foreach (var tick in stablecoinTicks.KnownAt(now))
            {
                stablecoin.Record(tick);
            }

            if (now - basisRefreshedAt < basisRefresh)
            {
                return;
            }

            basisRefreshedAt = now;
            if (stablecoin.IndexAt(now) is { } basis)
            {
                spot.ApplyBasis(new StablecoinBasis(basis.Price, basis.QuotedAt));
            }
        }

        public void FollowSpot(DateTimeOffset now)
        {
            foreach (var tick in spotTicks.KnownAt(now))
            {
                spot.Record(tick);
            }

            if (spot.IndexAt(now) is { } index && index != sheet.LatestSpot)
            {
                sheet.QuoteSpot(index);
                revaluation.MarkChanged();
            }
        }

        public void FollowOptions(DateTimeOffset now)
        {
            foreach (var venueQuotes in optionQuotes.KnownAt(now).GroupBy(quote => quote.Venue, StringComparer.Ordinal))
            {
                var venueChain = ChainQuotedBy(venueQuotes.Key);
                venueChain.Merge(venueQuotes.Select(quote => quote.Tick));
                foreach (var quote in venueQuotes)
                {
                    venueChain.RecordForward(quote.Forward);
                }

                sheet.QuoteMarket(
                    venueQuotes.Key,
                    venueChain.LatestQuotedAt,
                    [.. venueChain.Latest.Select(tick => new VenueOptionQuote(tick.Strike, tick.Right, tick.Quote))],
                    venueChain.LatestForward);
                revaluation.MarkChanged();
            }
        }

        public OptionChainPricingSheet? RevaluedAt(DateTimeOffset now)
        {
            if (!revaluation.IsDueAt(now))
            {
                return null;
            }

            revaluation.RevaluedAt(now);
            return sheet.Revalue(now) is null ? null : sheet;
        }

        private VenueChainQuotes ChainQuotedBy(string venue)
        {
            if (!quotesByVenue.TryGetValue(venue, out var venueChain))
            {
                venueChain = new VenueChainQuotes();
                quotesByVenue[venue] = venueChain;
            }

            return venueChain;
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
