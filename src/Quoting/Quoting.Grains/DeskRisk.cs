using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed class DeskRisk
{
    private readonly TimeProvider timeProvider;
    private readonly DeskExposure exposure;
    private readonly DeskBook book;
    private readonly HedgeLedger hedgeLedger;
    private readonly UnitShocks shocks = new();
    private readonly OptionExpiry expiresAt;

    public DeskRisk(IReadOnlyList<DeskChainGreeks> held, HedgeLedger hedgeLedger, OptionExpiry expiresAt, TimeProvider timeProvider)
    {
        this.hedgeLedger = hedgeLedger;
        this.expiresAt = expiresAt;
        this.timeProvider = timeProvider;
        exposure = new DeskExposure(held.Select(QuoteStreamMapping.ToEntity), expiresAt);
        book = new DeskBook(expiresAt);
        BookHoldings(held);
    }

    public IReadOnlyList<HedgeFlow> ListHedgeFlows() => hedgeLedger.ListFlows();

    public DateTimeOffset HedgeFlowsCompleteSince => hedgeLedger.CompleteSince;

    public decimal NetVegaPerVolatilityPoint => exposure.NetVegaPerVolatilityPoint;

    public decimal WorstStressLoss => StressLossLimit.WorstLossOf(ProfitAndLossUnderStress(HeldChains()));

    public DeskUnderlyingExposure[] ExposureByUnderlying() =>
        [.. exposure.ByUnderlying().Select(underlying => new DeskUnderlyingExposure(underlying.UnderlyingSymbol, underlying.DollarDelta, underlying.VegaPerVolatilityPoint))];

    public DeskExpiryVega? ExpiryWithTheMostVega() =>
        exposure.ExpiryWithTheMostVega() is { } expiry ? new DeskExpiryVega(expiry.UnderlyingSymbol, expiry.ExpiryDate, expiry.VegaPerVolatilityPoint) : null;

    public DeskNearExpiryLoss? LargestNearExpiryLoss(NearExpiryWatch watch) =>
        watch.LargestOf(HeldChains().Select(QuoteStreamMapping.ToStressedChain), shocks.ChangesOf, expiresAt, timeProvider.GetUtcNow()) is { } nearExpiry
            ? new DeskNearExpiryLoss(nearExpiry.UnderlyingSymbol, nearExpiry.ExpiryDate, nearExpiry.Loss)
            : null;

    public IEnumerable<DeskChainGreeks> HeldChains()
    {
        var greeks = exposure.HeldChains().ToDictionary(chain => (chain.UnderlyingSymbol, chain.ExpiryDate));
        return greeks.Keys.Union(book.OpenChains).Select(chain => QuoteStreamMapping.ToContract(
            greeks.GetValueOrDefault(chain) ?? new ChainGreeks(chain.UnderlyingSymbol, chain.ExpiryDate, 0m, 0m),
            book.UnitsHeldOn(chain.UnderlyingSymbol, chain.ExpiryDate)));
    }

    public void ForgetExpiredChains()
    {
        exposure.ForgetExpiredChains(timeProvider.GetUtcNow());
        book.ForgetExpiredChains(timeProvider.GetUtcNow());
    }

    public RiskRefusal? RefusalOf(IReadOnlyList<DeskChainGreeks> trade, DeskLimits limits)
    {
        LearnShocksOf(trade);
        return exposure.RefusalOf([.. trade.Select(QuoteStreamMapping.ToEntity)], limits.Greeks)
            ?? limits.Stress.RefusalOf(ProfitAndLossUnderStress(HeldChains()), ProfitAndLossUnderStress(trade));
    }

    public (BookRisk Before, BookRisk After) MeasuredWith(IReadOnlyList<DeskChainGreeks> trade, string underlyingSymbol)
    {
        LearnShocksOf(trade);
        DeskChainGreeks[] held = [.. HeldChains()];
        return (BookRisk.Of(StressOf(held), underlyingSymbol), BookRisk.Of(StressOf([.. held, .. trade]), underlyingSymbol));
    }

    public decimal AcceptableShareOf(IReadOnlyList<DeskChainGreeks> trade, DeskLimits limits)
    {
        LearnShocksOf(trade);
        return Math.Min(
            exposure.AcceptableShareOf([.. trade.Select(QuoteStreamMapping.ToEntity)], limits.Greeks),
            limits.Stress.AcceptableShareOf(ProfitAndLossUnderStress(HeldChains()), ProfitAndLossUnderStress(trade)));
    }

    public void Book(IReadOnlyList<DeskChainGreeks> trade)
    {
        exposure.Book([.. trade.Select(QuoteStreamMapping.ToEntity)]);
        BookHoldings(trade);
        RecordUnderlyingTraded(trade, 1);
    }

    public void Release(IReadOnlyList<DeskChainGreeks> trade)
    {
        exposure.Release([.. trade.Select(QuoteStreamMapping.ToEntity)]);
        foreach (var chain in trade)
        {
            book.Release(chain.UnderlyingSymbol, chain.ExpiryDate, QuoteStreamMapping.ToHeldUnits(chain));
        }

        RecordUnderlyingTraded(trade, -1);
    }

    public void Book(DeskHedge hedge, decimal fees)
    {
        exposure.Book([hedge.Greeks]);
        book.Book(hedge.UnderlyingSymbol, DeskHedge.HeldWithoutExpiry, hedge.Holdings.Units);
        hedgeLedger.Record(hedge.UnderlyingSymbol, hedge.Holdings.Units.Sum(held => held.Units), hedge.DollarDelta, fees, timeProvider.GetUtcNow());
    }

    public void LearnShocks(IEnumerable<UnitShockLine> measured)
    {
        foreach (var shock in measured)
        {
            shocks.Learn(shock.UnderlyingSymbol, shock.InstrumentId, shock.ChangesAfterEachMove);
        }
    }

    public void ForgetShocksOfWhatIsNoLongerHeld() =>
        shocks.KeepOnly(HeldChains().SelectMany(chain => (chain.HeldUnits ?? []).Select(unit => (chain.UnderlyingSymbol, unit.InstrumentId))));

    public IReadOnlyList<string>? UnderlyingsHedgedSince(DateTimeOffset since)
    {
        if (!hedgeLedger.Covers(since))
        {
            return null;
        }

        var held = book.OpenChains.Where(chain => chain.ExpiryDate == DeskHedge.HeldWithoutExpiry).Select(chain => chain.UnderlyingSymbol);
        return [.. held.Union(hedgeLedger.UnderlyingsTradedSince(since)).Order(StringComparer.Ordinal)];
    }

    public HedgeResultLine HedgeResultOf(string underlyingSymbol, DateTimeOffset since, SpotHistoryReading spots)
    {
        if (book.UnitsHeldOn(underlyingSymbol, DeskHedge.HeldWithoutExpiry) is not { } unitsHeld)
        {
            return new HedgeResultLine(underlyingSymbol, null);
        }

        var movement = hedgeLedger.MovementSince(since, underlyingSymbol, unitsHeld.Sum(held => held.Units));
        var start = spots.SampledAt.AsSpan().IndexOf(HedgeLedger.QuarterOf(since));
        return new HedgeResultLine(underlyingSymbol, movement.ResultAt(start < 0 ? null : PriceOf(spots.Prices[start]), PriceOf(spots.Spot)));
    }

    private static decimal? PriceOf(double? spot) => spot is { } price ? decimal.Round((decimal)price, 8) : null;

    private void BookHoldings(IEnumerable<DeskChainGreeks> chains)
    {
        foreach (var chain in chains)
        {
            book.Book(chain.UnderlyingSymbol, chain.ExpiryDate, QuoteStreamMapping.ToHeldUnits(chain));
        }
    }

    private void RecordUnderlyingTraded(IEnumerable<DeskChainGreeks> trade, int sign)
    {
        foreach (var chain in trade.Where(chain => chain.ExpiryDate == DeskHedge.HeldWithoutExpiry))
        {
            hedgeLedger.Record(chain.UnderlyingSymbol, sign * (chain.HeldUnits ?? []).Sum(unit => unit.Units), sign * chain.DollarDelta, 0m, timeProvider.GetUtcNow());
        }
    }

    private IReadOnlyList<decimal> ProfitAndLossUnderStress(IEnumerable<DeskChainGreeks> chains) => StressOf(chains).SumProfitAndLoss();

    private DeskStress StressOf(IEnumerable<DeskChainGreeks> chains) =>
        DeskStress.Of(StressGrid.Default, [.. chains.Select(QuoteStreamMapping.ToStressedChain)], shocks.ChangesOf);

    private void LearnShocksOf(IEnumerable<DeskChainGreeks> trade)
    {
        foreach (var chain in trade)
        {
            foreach (var unit in chain.HeldUnits ?? [])
            {
                if (unit.ChangesAfterEachMove is { } changes)
                {
                    shocks.Learn(chain.UnderlyingSymbol, unit.InstrumentId, changes);
                }
            }
        }
    }
}
