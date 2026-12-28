namespace Quoting.Entities;

public enum DeskLimit
{
    NetDollarDeltaPerUnderlying,
    NetVega,
    NetVegaPerExpiry,
    StressLoss,
}

public enum LimitRaiseRefusal
{
    ReasonMissing,
    NotAboveTheLimit,
    TooHigh,
    AlreadyAsked,
    NoLongerAsked,
    SameTrader,
}

public sealed record DeskLimits(DeskGreekLimits Greeks, StressLossLimit Stress)
{
    public decimal Of(DeskLimit limit) => limit switch
    {
        DeskLimit.NetDollarDeltaPerUnderlying => Greeks.MaximumNetDollarDeltaPerUnderlying,
        DeskLimit.NetVega => Greeks.MaximumNetVegaPerVolatilityPoint,
        DeskLimit.NetVegaPerExpiry => Greeks.MaximumNetVegaPerExpiry,
        DeskLimit.StressLoss => Stress.MaximumLoss,
        _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "Unknown desk limit."),
    };

    public DeskLimits With(DeskLimit limit, decimal amount) => limit switch
    {
        DeskLimit.NetDollarDeltaPerUnderlying => this with { Greeks = Greeks with { MaximumNetDollarDeltaPerUnderlying = amount } },
        DeskLimit.NetVega => this with { Greeks = Greeks with { MaximumNetVegaPerVolatilityPoint = amount } },
        DeskLimit.NetVegaPerExpiry => this with { Greeks = Greeks with { MaximumNetVegaPerExpiry = amount } },
        DeskLimit.StressLoss => this with { Stress = new StressLossLimit(amount) },
        _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "Unknown desk limit."),
    };
}

public sealed record DeskTrader(string Id, string Name);

public sealed record LimitRaise(
    Guid Id,
    DeskLimit Limit,
    decimal UsualLimit,
    decimal RaisedTo,
    string Reason,
    DeskTrader AskedBy,
    DateTimeOffset AskedAt,
    DateTimeOffset EndsAt,
    DeskTrader? ApprovedBy = null,
    DateTimeOffset? ApprovedAt = null)
{
    public bool IsApproved => ApprovedBy is not null;

    public bool MayBeApprovedBy(string traderId) => !IsApproved && !string.Equals(AskedBy.Id, traderId, StringComparison.Ordinal);
}

public readonly record struct LimitRaiseOutcome(LimitRaise? Raise, LimitRaiseRefusal? Refusal)
{
    public static implicit operator LimitRaiseOutcome(LimitRaise raise) => new(raise, null);

    public static implicit operator LimitRaiseOutcome(LimitRaiseRefusal refusal) => new(null, refusal);
}

public sealed class LimitRaises(IEnumerable<LimitRaise>? kept = null)
{
    public const int LongestReason = 200;
    public const decimal LargestMultiple = 2m;

    private readonly List<LimitRaise> raises = [.. kept ?? []];

    public IReadOnlyList<LimitRaise> OpenAt(DateTimeOffset now)
    {
        raises.RemoveAll(raise => now >= raise.EndsAt);
        return [.. raises];
    }

    public DeskLimits AppliedTo(DeskLimits usual, DateTimeOffset now) =>
        OpenAt(now)
            .Where(raise => raise.IsApproved)
            .Aggregate(usual, (limits, raise) => limits.With(raise.Limit, Math.Max(limits.Of(raise.Limit), raise.RaisedTo)));

    public LimitRaiseOutcome Ask(DeskLimit limit, decimal raisedTo, string reason, DeskTrader trader, DeskLimits usual, DateTimeOffset now)
    {
        var usualLimit = usual.Of(limit);
        var trimmedReason = reason.Trim();
        if (trimmedReason.Length is 0 or > LongestReason)
        {
            return LimitRaiseRefusal.ReasonMissing;
        }

        if (raisedTo <= usualLimit)
        {
            return LimitRaiseRefusal.NotAboveTheLimit;
        }

        if (raisedTo > usualLimit * LargestMultiple)
        {
            return LimitRaiseRefusal.TooHigh;
        }

        if (OpenAt(now).Any(raise => raise.Limit == limit))
        {
            return LimitRaiseRefusal.AlreadyAsked;
        }

        var asked = new LimitRaise(Guid.CreateVersion7(now), limit, usualLimit, raisedTo, trimmedReason, trader, now, EndOfTheDayOf(now));
        raises.Add(asked);
        return asked;
    }

    public LimitRaiseOutcome Approve(Guid raiseId, DeskTrader trader, DateTimeOffset now)
    {
        if (OpenAt(now).FirstOrDefault(raise => raise.Id == raiseId) is not { IsApproved: false } asked)
        {
            return LimitRaiseRefusal.NoLongerAsked;
        }

        if (!asked.MayBeApprovedBy(trader.Id))
        {
            return LimitRaiseRefusal.SameTrader;
        }

        var approved = asked with { ApprovedBy = trader, ApprovedAt = now };
        raises[raises.IndexOf(asked)] = approved;
        return approved;
    }

    public LimitRaiseOutcome End(Guid raiseId, DateTimeOffset now)
    {
        if (OpenAt(now).FirstOrDefault(raise => raise.Id == raiseId) is not { } ended)
        {
            return LimitRaiseRefusal.NoLongerAsked;
        }

        raises.Remove(ended);
        return ended;
    }

    private static DateTimeOffset EndOfTheDayOf(DateTimeOffset now) => new(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
}
