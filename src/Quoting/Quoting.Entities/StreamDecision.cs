namespace Quoting.Entities;

public enum StreamDecisionKind
{
    Requested,
    AutomaticPricingAdjusted,
    PricedManually,
    Pulled,
    Resumed,
    Rejected,
    HitRefused,
    Traded,
    Cancelled,
    Expired,
    Restored,
    VolatilityShifted,
}

public readonly record struct StreamDecision(DateTimeOffset At, string DecidedBy, StreamDecisionKind Kind, string Detail);
