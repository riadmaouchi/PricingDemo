namespace Quoting.Entities;

public readonly record struct HeldUnits(Guid InstrumentId, decimal Units)
{
    public static readonly Guid Underlying = Guid.Empty;

    public bool IsTheUnderlying => InstrumentId == Underlying;
}

public sealed record ChainHoldings(string UnderlyingSymbol, DateOnly ExpiryDate, IReadOnlyList<HeldUnits> Units);

public sealed class DeskBook(OptionExpiry expiresAt)
{
    private readonly Dictionary<(string UnderlyingSymbol, DateOnly ExpiryDate), Dictionary<Guid, decimal>> tracked = [];
    private readonly HashSet<(string UnderlyingSymbol, DateOnly ExpiryDate)> untracked = [];

    public IEnumerable<(string UnderlyingSymbol, DateOnly ExpiryDate)> OpenChains =>
        tracked.Where(chain => chain.Value.Count > 0).Select(chain => chain.Key);

    public void Book(string underlyingSymbol, DateOnly expiryDate, IReadOnlyList<HeldUnits>? units) => Add(underlyingSymbol, expiryDate, units, 1);

    public void Release(string underlyingSymbol, DateOnly expiryDate, IReadOnlyList<HeldUnits>? units) => Add(underlyingSymbol, expiryDate, units, -1);

    public IReadOnlyList<HeldUnits>? UnitsHeldOn(string underlyingSymbol, DateOnly expiryDate)
    {
        var chain = (underlyingSymbol, expiryDate);
        return !untracked.Contains(chain) && tracked.TryGetValue(chain, out var units)
            ? [.. units.OrderBy(held => held.Key).Select(held => new HeldUnits(held.Key, held.Value))]
            : null;
    }

    public void ForgetExpiredChains(DateTimeOffset now)
    {
        foreach (var expired in tracked.Keys.Union(untracked).Where(chain => now >= expiresAt(chain.UnderlyingSymbol, chain.ExpiryDate)).ToArray())
        {
            tracked.Remove(expired);
            untracked.Remove(expired);
        }
    }

    private void Add(string underlyingSymbol, DateOnly expiryDate, IReadOnlyList<HeldUnits>? units, int sign)
    {
        var chain = (underlyingSymbol, expiryDate);
        if (units is null)
        {
            untracked.Add(chain);
            return;
        }

        if (!tracked.TryGetValue(chain, out var held))
        {
            tracked[chain] = held = [];
        }

        foreach (var (instrumentId, traded) in units)
        {
            held[instrumentId] = held.GetValueOrDefault(instrumentId) + (sign * traded);
            if (held[instrumentId] == 0m)
            {
                held.Remove(instrumentId);
            }
        }
    }
}
