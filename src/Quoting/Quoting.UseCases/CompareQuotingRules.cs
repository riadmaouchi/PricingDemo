using Quoting.Entities;

namespace Quoting.UseCases;

public sealed record LiveQuoting(
    TimeSpan StreamLifetime,
    TimeSpan QuoteValidity,
    TimeSpan RefreshInterval,
    TimeSpan MarketDataTolerance,
    TimeSpan InventoryRefreshInterval,
    DeskRiskLimits RiskLimits,
    DeskGreekLimits GreekLimits);

public sealed record QuotingRulesToCompare(
    string UnderlyingSymbol,
    DateTimeOffset From,
    DateTimeOffset Before,
    TimeSpan ClientReaction,
    ClientTiers Tiers,
    IReadOnlyList<AutoPricingRules> Settings);

public sealed record QuotingRulesComparison(
    int RecordedRequests,
    int WithoutATrade,
    int WithoutAMarket,
    TimeSpan MarketToReplay,
    IReadOnlyList<QuoteBacktestReport> Reports)
{
    public bool IsTooLongToReplay => MarketToReplay > CompareQuotingRules.LongestReplay;
}

public sealed class CompareQuotingRules(IRecordedRequests recordedRequests, IRecordedValuations recordedValuations, LiveQuoting live)
{
    public static readonly TimeSpan LongestReplay = TimeSpan.FromHours(2);
    public static readonly TimeSpan LastValuationMargin = TimeSpan.FromSeconds(2);

    public async Task<QuotingRulesComparison?> RunAsync(QuotingRulesToCompare comparison, CancellationToken cancellationToken)
    {
        if (await recordedRequests.SettledBetweenAsync(comparison.UnderlyingSymbol, comparison.From, comparison.Before, cancellationToken) is not { } recorded)
        {
            return null;
        }

        var traded = recorded.Where(request => request.Trade is not null).ToList();
        var chains = traded
            .SelectMany(request => request.Strategy.Legs.Select(leg => (leg.Option, Period: PeriodOf(request))))
            .GroupBy(leg => leg.Option.ExpiryDate)
            .Select(chain => (ExpiryDate: chain.Key, OptionIds: chain.Select(leg => leg.Option.OptionId).ToHashSet(), Periods: ReplayedPeriod.Joined(chain.Select(leg => leg.Period))))
            .ToList();
        var marketToReplay = chains.SelectMany(chain => chain.Periods).Aggregate(TimeSpan.Zero, (total, period) => total + period.Duration);
        var withoutATrade = recorded.Count - traded.Count;
        if (marketToReplay > LongestReplay)
        {
            return new QuotingRulesComparison(recorded.Count, withoutATrade, 0, marketToReplay, []);
        }

        var market = new Dictionary<Guid, List<PricedInstant>>();
        foreach (var (expiryDate, optionIds, periods) in chains)
        {
            foreach (var period in periods)
            {
                if (await recordedValuations.OfOptionsAsync(comparison.UnderlyingSymbol, expiryDate, optionIds, period, cancellationToken) is not { } valued)
                {
                    return null;
                }

                Keep(valued, market);
            }
        }

        var replayed = traded.Where(request => IsValuedDuring(PeriodOf(request), request.Strategy, market)).Select(AsAsked).ToList();
        var pricedByOption = market.ToDictionary(option => option.Key, option => (IReadOnlyList<PricedInstant>)option.Value);
        return new QuotingRulesComparison(
            recorded.Count,
            withoutATrade,
            traded.Count - replayed.Count,
            marketToReplay,
            [.. comparison.Settings.Select(rules => QuoteBacktest.Run(replayed, pricedByOption, SettingsOf(rules, comparison)))]);
    }

    private ReplayedPeriod PeriodOf(RecordedRequest request) =>
        new(request.RequestedAt, request.RequestedAt + live.StreamLifetime + MarkOutSchedule.Default.Horizons.Max() + LastValuationMargin);

    private static bool IsValuedDuring(ReplayedPeriod period, QuotedStrategy strategy, Dictionary<Guid, List<PricedInstant>> market) =>
        strategy.Legs.All(leg => market.TryGetValue(leg.Option.OptionId, out var priced)
            && priced.Exists(instant => instant.At >= period.From && instant.At < period.Before && instant.Inputs.IsQuotable));

    private static ReplayedRequest AsAsked(RecordedRequest request) =>
        new(request.RequestId, request.ClientId, request.Strategy, request.Trade!.Side, request.Quantity, request.Trade.Price, request.RequestedAt);

    private QuoteBacktestSettings SettingsOf(AutoPricingRules rules, QuotingRulesToCompare comparison) =>
        new(
            AutomaticPricing.Default,
            live.RefreshInterval,
            live.StreamLifetime,
            live.QuoteValidity,
            comparison.ClientReaction,
            live.MarketDataTolerance,
            new QuoteBacktestDesk(rules, comparison.Tiers, live.RiskLimits, live.GreekLimits, live.InventoryRefreshInterval));

    private static void Keep(IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>> valued, Dictionary<Guid, List<PricedInstant>> market)
    {
        foreach (var (optionId, instants) in valued)
        {
            if (!market.TryGetValue(optionId, out var kept))
            {
                market[optionId] = kept = [];
            }

            kept.AddRange(instants);
        }
    }
}
