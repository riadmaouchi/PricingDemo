namespace MarketData.Entities;

public sealed record OptionQuoteUpdate(string UnderlyingSymbol, DateOnly ExpiryDate, string Venue, DateTimeOffset QuotedAt, ListedOptionQuote Quote, VenueForward? Forward = null);

public sealed class OptionQuoteBook
{
    private readonly object gate = new();
    private readonly Dictionary<(string UnderlyingSymbol, DateOnly ExpiryDate, string Venue), ChainQuotes> chains = [];

    public void Record(OptionQuoteUpdate update)
    {
        lock (gate)
        {
            var chain = ChainOf((update.UnderlyingSymbol, update.ExpiryDate, update.Venue));

            if (update.Forward is { IsUsable: true } forward)
            {
                chain.LatestForward = forward;
            }

            var isKnown = chain.Quotes.TryGetValue(update.Quote.VenueSymbol, out var current);
            var isSameMarket = isKnown && update.Quote.HasSameMarketAs(current!);
            var quote = update.Quote;
            var quotedAt = update.QuotedAt;
            if (isKnown && !IsPublishedAfterTheKeptQuote(chain, update, current!, isSameMarket, ref quote, ref quotedAt))
            {
                return;
            }

            chain.Quotes[update.Quote.VenueSymbol] = quote;
            if (update.Quote.QuotedAt is { } venueTime)
            {
                chain.VenueTimes[update.Quote.VenueSymbol] = venueTime;
            }

            chain.LastQuotedAt = VenueTimeOrder.Later(quotedAt, chain.LastQuotedAt);
            var hasMoved = !isKnown || !isSameMarket;
            chain.HasChanged |= hasMoved;
            chain.IsRestampedSincePublished |= !hasMoved;
        }
    }

    private ChainQuotes ChainOf((string UnderlyingSymbol, DateOnly ExpiryDate, string Venue) key)
    {
        if (!chains.TryGetValue(key, out var chain))
        {
            chain = new ChainQuotes();
            chains[key] = chain;
        }

        return chain;
    }

    private static bool IsPublishedAfterTheKeptQuote(ChainQuotes chain, OptionQuoteUpdate update, ListedOptionQuote current, bool isSameMarket, ref ListedOptionQuote quote, ref DateTimeOffset quotedAt)
    {
        if (current == update.Quote)
        {
            return false;
        }

        if (update.Quote.QuotedAt is not { } incomingVenueTime
            || current.QuotedAt is not { } keptPublishedTime
            || !chain.VenueTimes.TryGetValue(update.Quote.VenueSymbol, out var keptVenueTime))
        {
            return true;
        }

        if (VenueTimeOrder.PublishedTimeOf(incomingVenueTime, isSameMarket, keptVenueTime, keptPublishedTime) is not { } publishedTime)
        {
            return false;
        }

        quote = publishedTime == incomingVenueTime ? update.Quote : update.Quote with { QuotedAt = publishedTime };
        quotedAt = VenueTimeOrder.Later(publishedTime, quotedAt);
        return true;
    }

    public IReadOnlyList<OptionChainQuotes> TakeChangedChains() => TakeChangedChains(DateTimeOffset.MinValue, TimeSpan.MaxValue);

    public IReadOnlyList<OptionChainQuotes> TakeChangedChains(DateTimeOffset now, TimeSpan livenessInterval)
    {
        lock (gate)
        {
            var changed = new List<OptionChainQuotes>();
            foreach (var ((underlyingSymbol, expiryDate, venue), chain) in chains)
            {
                var isDueForLiveness = chain.IsRestampedSincePublished && now - chain.LastPublishedAt >= livenessInterval;
                if (!chain.HasChanged && !isDueForLiveness)
                {
                    continue;
                }

                chain.HasChanged = false;
                chain.IsRestampedSincePublished = false;
                chain.LastPublishedAt = now;
                changed.Add(new OptionChainQuotes(
                    underlyingSymbol,
                    expiryDate,
                    venue,
                    chain.LastQuotedAt,
                    [.. chain.Quotes.Values.OrderBy(quote => quote.Strike).ThenBy(quote => quote.Right).ThenBy(quote => quote.VenueSymbol, StringComparer.Ordinal)],
                    chain.LatestForward));
            }

            return changed;
        }
    }

    private sealed class ChainQuotes
    {
        public Dictionary<string, ListedOptionQuote> Quotes { get; } = [with(StringComparer.Ordinal)];

        public Dictionary<string, DateTimeOffset> VenueTimes { get; } = [with(StringComparer.Ordinal)];

        public DateTimeOffset LastQuotedAt { get; set; }

        public VenueForward? LatestForward { get; set; }

        public bool HasChanged { get; set; }

        public bool IsRestampedSincePublished { get; set; }

        public DateTimeOffset LastPublishedAt { get; set; } = DateTimeOffset.MinValue;
    }
}
