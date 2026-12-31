namespace Quoting.Entities;

public sealed record HedgeFlow(string UnderlyingSymbol, DateTimeOffset QuarterOfAnHour, decimal Units, decimal DollarsPaid, decimal Fees);

public sealed record HedgeMovement(decimal UnitsHeldBefore, decimal UnitsTraded, decimal DollarsPaid, decimal Fees)
{
    public decimal? ResultAt(decimal? priceAtTheStart, decimal? priceNow)
    {
        if (UnitsHeldBefore == 0m && UnitsTraded == 0m)
        {
            return -DollarsPaid - Fees;
        }

        if (priceNow is not { } now)
        {
            return null;
        }

        var tradedSince = (UnitsTraded * now) - DollarsPaid - Fees;
        if (UnitsHeldBefore == 0m)
        {
            return tradedSince;
        }

        return priceAtTheStart is { } start ? (UnitsHeldBefore * (now - start)) + tradedSince : null;
    }
}

public sealed class HedgeLedger(DateTimeOffset completeSince, IEnumerable<HedgeFlow> flows)
{
    public static readonly TimeSpan Span = TimeSpan.FromHours(26);
    private static readonly TimeSpan QuarterOfAnHour = TimeSpan.FromMinutes(15);

    private readonly Dictionary<(string UnderlyingSymbol, DateTimeOffset QuarterOfAnHour), HedgeFlow> flowsByQuarter =
        flows.ToDictionary(flow => (flow.UnderlyingSymbol, flow.QuarterOfAnHour));

    public DateTimeOffset CompleteSince { get; private set; } = completeSince;

    public IReadOnlyList<HedgeFlow> ListFlows() => [.. flowsByQuarter.Values.OrderBy(flow => flow.QuarterOfAnHour).ThenBy(flow => flow.UnderlyingSymbol, StringComparer.Ordinal)];

    public static DateTimeOffset QuarterOf(DateTimeOffset instant) => new(instant.UtcTicks - (instant.UtcTicks % QuarterOfAnHour.Ticks), TimeSpan.Zero);

    public void Record(string underlyingSymbol, decimal units, decimal dollarsPaid, decimal fees, DateTimeOffset at)
    {
        var quarter = QuarterOf(at);
        var known = flowsByQuarter.GetValueOrDefault((underlyingSymbol, quarter)) ?? new HedgeFlow(underlyingSymbol, quarter, 0m, 0m, 0m);
        flowsByQuarter[(underlyingSymbol, quarter)] = known with { Units = known.Units + units, DollarsPaid = known.DollarsPaid + dollarsPaid, Fees = known.Fees + fees };
        ForgetBefore(QuarterOf(at - Span));
    }

    public bool Covers(DateTimeOffset start) => QuarterOf(start) >= CompleteSince;

    public IReadOnlyList<string> UnderlyingsTradedSince(DateTimeOffset start) =>
        [.. Since(start).Select(flow => flow.UnderlyingSymbol).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    public HedgeMovement MovementSince(DateTimeOffset start, string underlyingSymbol, decimal unitsHeldNow)
    {
        var since = Since(start).Where(flow => flow.UnderlyingSymbol == underlyingSymbol).ToArray();
        var units = since.Sum(flow => flow.Units);
        return new HedgeMovement(unitsHeldNow - units, units, since.Sum(flow => flow.DollarsPaid), since.Sum(flow => flow.Fees));
    }

    private IEnumerable<HedgeFlow> Since(DateTimeOffset start) => flowsByQuarter.Values.Where(flow => flow.QuarterOfAnHour >= QuarterOf(start));

    private void ForgetBefore(DateTimeOffset oldest)
    {
        var forgotten = flowsByQuarter.Keys.Where(flow => flow.QuarterOfAnHour < oldest).ToArray();
        foreach (var flow in forgotten)
        {
            flowsByQuarter.Remove(flow);
        }

        if (forgotten.Length > 0 && CompleteSince < oldest)
        {
            CompleteSince = oldest;
        }
    }
}
