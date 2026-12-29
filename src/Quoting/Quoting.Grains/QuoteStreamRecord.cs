using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public static class QuotingStorage
{
    public const string Name = "quoting";
}

[GenerateSerializer]
[Alias("Quoting.AwaitedHedge")]
public sealed record AwaitedHedge(
    [property: Id(0)] Guid HedgeId,
    [property: Id(1)] string UnderlyingSymbol,
    [property: Id(2)] string Side,
    [property: Id(3)] decimal Units,
    [property: Id(4)] string DecidedBy,
    [property: Id(5)] decimal? LimitPrice);

[GenerateSerializer]
[Alias("Quoting.QuotingDeskRecord")]
public sealed class QuotingDeskRecord
{
    [Id(0)]
    public DateTimeOffset? HaltedAt { get; set; }

    [Id(1)]
    public string? HaltedBy { get; set; }

    [Id(2)]
    public string? HaltReason { get; set; }

    [Id(3)]
    public List<Guid> FollowedRequests { get; set; } = [];

    [Id(4)]
    public List<DeskChainGreeks> HeldGreeks { get; set; } = [];

    [Id(5)]
    public List<AutoPricingRuleLine>? AutoPricingRules { get; set; }

    [Id(6)]
    public string? AutoPricingRulesChangedBy { get; set; }

    [Id(7)]
    public DateTimeOffset? AutoPricingRulesChangedAt { get; set; }

    [Id(8)]
    public Dictionary<string, string>? ClientTiers { get; set; }

    [Id(9)]
    public List<DeskHedgeLine>? Hedges { get; set; }

    [Id(10)]
    public List<Guid>? HedgeOrders { get; set; }

    [Id(11)]
    public List<FollowedParentOrder>? ParentOrders { get; set; }

    [Id(12)]
    public List<DeskLiftedHalt>? LiftedHalts { get; set; }

    [Id(13)]
    public List<UntoldDeskDecision>? UntoldDecisions { get; set; }

    [Id(14)]
    public List<DeskLimitRaise>? LimitRaises { get; set; }

    [Id(15)]
    public List<AwaitedHedge>? AwaitedHedges { get; set; }

    [Id(16)]
    public List<HedgeFlowLine>? HedgeFlows { get; set; }

    [Id(17)]
    public DateTimeOffset? HedgeFlowsCompleteSince { get; set; }

    public HedgeLedger ToHedgeLedger(DateTimeOffset now) =>
        new(HedgeFlowsCompleteSince ?? (HasEverHedged ? now : DateTimeOffset.MinValue), (HedgeFlows ?? []).Select(QuoteStreamMapping.ToEntity));

    private bool HasEverHedged => Hedges is { Count: > 0 } || HeldGreeks.Exists(chain => chain.ExpiryDate == DeskHedge.HeldWithoutExpiry);

    public QuotingDesk ToDesk() =>
        new(HaltOrNone(), [.. (LiftedHalts ?? []).Select(line => new LiftedDeskHalt(new DeskHalt(line.HaltedAt, line.HaltedBy, line.Reason), line.LiftedAt, line.LiftedBy))]);

    private DeskHalt? HaltOrNone() => HaltedAt is { } at ? new DeskHalt(at, HaltedBy ?? string.Empty, HaltReason ?? string.Empty) : null;
}

