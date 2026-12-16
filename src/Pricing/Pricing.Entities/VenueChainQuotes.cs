namespace Pricing.Entities;

public readonly record struct VenueOptionTick(string VenueSymbol, double Strike, OptionRight Right, OptionMarketQuote Quote, DateTimeOffset QuotedAt);

public sealed class VenueChainQuotes
{
    private readonly Dictionary<string, VenueOptionTick> latestBySymbol = [with(StringComparer.Ordinal)];

    public IReadOnlyCollection<VenueOptionTick> Latest => latestBySymbol.Values;

    public DateTimeOffset LatestQuotedAt { get; private set; }

    public VenueForwardQuote? LatestForward { get; private set; }

    public bool RecordForward(VenueForwardQuote? forward)
    {
        if (forward is not { IsUsable: true } incoming || (LatestForward is { } current && current.QuotedAt >= incoming.QuotedAt))
        {
            return false;
        }

        LatestForward = incoming;
        return true;
    }

    public bool Merge(IEnumerable<VenueOptionTick> ticks)
    {
        var accepted = false;
        foreach (var tick in ticks)
        {
            if (latestBySymbol.TryGetValue(tick.VenueSymbol, out var current) && current.QuotedAt >= tick.QuotedAt)
            {
                continue;
            }

            latestBySymbol[tick.VenueSymbol] = tick;
            LatestQuotedAt = tick.QuotedAt > LatestQuotedAt ? tick.QuotedAt : LatestQuotedAt;
            accepted = true;
        }

        return accepted;
    }
}
