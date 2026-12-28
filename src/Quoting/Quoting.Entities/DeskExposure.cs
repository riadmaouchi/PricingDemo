namespace Quoting.Entities;

public sealed record ChainGreeks(string UnderlyingSymbol, DateOnly ExpiryDate, decimal DollarDelta, decimal VegaPerVolatilityPoint);

public sealed record UnderlyingExposure(string UnderlyingSymbol, decimal DollarDelta, decimal VegaPerVolatilityPoint);

public sealed record DeskGreekLimits(decimal MaximumNetDollarDeltaPerUnderlying, decimal MaximumNetVegaPerVolatilityPoint, decimal MaximumNetVegaPerExpiry)
{
    public static readonly DeskGreekLimits Default = new(5_000_000m, 250_000m, 150_000m);
}

public delegate DateTimeOffset OptionExpiry(string underlyingSymbol, DateOnly expiryDate);

public sealed class DeskExposure
{
    private static readonly TimeOnly CryptoExpiryTime = new(8, 0);
    private readonly OptionExpiry expiresAt;
    private readonly Dictionary<(string UnderlyingSymbol, DateOnly ExpiryDate), (decimal DollarDelta, decimal Vega)> chains = [];

    public DeskExposure(IEnumerable<ChainGreeks>? held = null, OptionExpiry? expiresAt = null)
    {
        this.expiresAt = expiresAt ?? CryptoExpiry;
        foreach (var chain in held ?? [])
        {
            Add(chain, 1);
        }
    }

    private static DateTimeOffset CryptoExpiry(string underlyingSymbol, DateOnly expiryDate) => new(expiryDate.ToDateTime(CryptoExpiryTime), TimeSpan.Zero);

    public IReadOnlyList<ChainGreeks> HeldChains() =>
        [.. chains.Select(chain => new ChainGreeks(chain.Key.UnderlyingSymbol, chain.Key.ExpiryDate, chain.Value.DollarDelta, chain.Value.Vega))];

    public IReadOnlyList<UnderlyingExposure> ByUnderlying() =>
        [
            .. chains
                .GroupBy(chain => chain.Key.UnderlyingSymbol, StringComparer.Ordinal)
                .OrderBy(underlying => underlying.Key, StringComparer.Ordinal)
                .Select(underlying => new UnderlyingExposure(underlying.Key, underlying.Sum(chain => chain.Value.DollarDelta), underlying.Sum(chain => chain.Value.Vega))),
        ];

    public decimal NetVegaPerVolatilityPoint => chains.Values.Sum(chain => chain.Vega);

    public void ForgetExpiredChains(DateTimeOffset now)
    {
        foreach (var expired in chains.Keys.Where(chain => now >= expiresAt(chain.UnderlyingSymbol, chain.ExpiryDate)).ToArray())
        {
            chains.Remove(expired);
        }
    }

    public RiskRefusal? RefusalOf(IReadOnlyList<ChainGreeks> trade, DeskGreekLimits limits)
    {
        foreach (var underlying in trade.Select(chain => chain.UnderlyingSymbol).Distinct(StringComparer.Ordinal))
        {
            var held = DollarDeltaOf(underlying);
            var after = held + trade.Where(chain => chain.UnderlyingSymbol == underlying).Sum(chain => chain.DollarDelta);
            if (IsBeyondAndGrowing(held, after, limits.MaximumNetDollarDeltaPerUnderlying))
            {
                return RiskRefusal.NetDeltaTooLarge;
            }
        }

        var vegaAfter = NetVegaPerVolatilityPoint + trade.Sum(chain => chain.VegaPerVolatilityPoint);
        if (IsBeyondAndGrowing(NetVegaPerVolatilityPoint, vegaAfter, limits.MaximumNetVegaPerVolatilityPoint))
        {
            return RiskRefusal.NetVegaTooLarge;
        }

        return VegaByExpiry(trade).Any(expiry => IsBeyondAndGrowing(expiry.Held, expiry.Held + expiry.Traded, limits.MaximumNetVegaPerExpiry)) ? RiskRefusal.ExpiryVegaTooLarge : null;
    }

    public decimal AcceptableShareOf(IReadOnlyList<ChainGreeks> trade, DeskGreekLimits limits)
    {
        var deltaShares = trade
            .GroupBy(chain => chain.UnderlyingSymbol, StringComparer.Ordinal)
            .Select(underlying => ShareWithin(DollarDeltaOf(underlying.Key), underlying.Sum(chain => chain.DollarDelta), limits.MaximumNetDollarDeltaPerUnderlying));
        var vegaShare = ShareWithin(NetVegaPerVolatilityPoint, trade.Sum(chain => chain.VegaPerVolatilityPoint), limits.MaximumNetVegaPerVolatilityPoint);
        var expiryShares = VegaByExpiry(trade).Select(expiry => ShareWithin(expiry.Held, expiry.Traded, limits.MaximumNetVegaPerExpiry));
        return deltaShares.Concat(expiryShares).Append(vegaShare).Min();
    }

    public ChainGreeks? ExpiryWithTheMostVega() =>
        HeldChains().Where(chain => chain.VegaPerVolatilityPoint != 0).OrderBy(chain => chain.ExpiryDate).MaxBy(chain => Math.Abs(chain.VegaPerVolatilityPoint));

    private IEnumerable<(decimal Held, decimal Traded)> VegaByExpiry(IReadOnlyList<ChainGreeks> trade) =>
        trade
            .GroupBy(chain => (chain.UnderlyingSymbol, chain.ExpiryDate))
            .Select(expiry => (chains.GetValueOrDefault(expiry.Key).Vega, expiry.Sum(chain => chain.VegaPerVolatilityPoint)));

    private static decimal ShareWithin(decimal held, decimal traded, decimal limit)
    {
        if (traded == 0)
        {
            return 1m;
        }

        var reachable = Math.Max(limit, Math.Abs(held));
        return Math.Clamp((reachable - Math.Sign(traded) * held) / Math.Abs(traded), 0m, 1m);
    }

    public void Book(IReadOnlyList<ChainGreeks> trade)
    {
        foreach (var chain in trade)
        {
            Add(chain, 1);
        }
    }

    public void Release(IReadOnlyList<ChainGreeks> trade)
    {
        foreach (var chain in trade)
        {
            Add(chain, -1);
        }
    }

    private decimal DollarDeltaOf(string underlyingSymbol) =>
        chains.Where(chain => chain.Key.UnderlyingSymbol == underlyingSymbol).Sum(chain => chain.Value.DollarDelta);

    private static bool IsBeyondAndGrowing(decimal held, decimal after, decimal limit) => Math.Abs(after) > limit && Math.Abs(after) > Math.Abs(held);

    private void Add(ChainGreeks chain, int sign)
    {
        var key = (chain.UnderlyingSymbol, chain.ExpiryDate);
        var held = chains.TryGetValue(key, out var current) ? current : default;
        var next = (held.DollarDelta + (sign * chain.DollarDelta), held.Vega + (sign * chain.VegaPerVolatilityPoint));
        if (next is { Item1: 0, Item2: 0 })
        {
            chains.Remove(key);
            return;
        }

        chains[key] = next;
    }
}
