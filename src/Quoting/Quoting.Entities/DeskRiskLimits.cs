namespace Quoting.Entities;

public enum RiskRefusal
{
    DeskHalted,
    QuantityTooLarge,
    TooManyOpenStreams,
    PremiumTooLarge,
    NotionalTooLarge,
    VegaTooLarge,
    NetDeltaTooLarge,
    NetVegaTooLarge,
    StressLossTooLarge,
    ExpiryVegaTooLarge,
}

public readonly record struct TradeExposure(decimal Contracts, decimal NetPremium, decimal GrossPremium, decimal UnderlyingNotional, decimal VegaPerVolatilityPoint);

public sealed record DeskRiskLimits(
    decimal MaximumQuantity,
    decimal MaximumPremiumPerTrade,
    int MaximumOpenStreamsPerClient,
    decimal MaximumNotionalPerTrade = 50_000_000m,
    decimal MaximumVegaPerVolatilityPointPerTrade = 100_000m)
{
    public static readonly DeskRiskLimits Default = new(1_000m, 5_000_000m, 10);

    public RiskRefusal? RefusalOfRequest(decimal quantity, int openStreamsOfTheClient, bool isDeskHalted)
    {
        if (isDeskHalted)
        {
            return RiskRefusal.DeskHalted;
        }

        if (quantity > MaximumQuantity)
        {
            return RiskRefusal.QuantityTooLarge;
        }

        return openStreamsOfTheClient >= MaximumOpenStreamsPerClient ? RiskRefusal.TooManyOpenStreams : null;
    }

    public RiskRefusal? RefusalOfTrade(TradeExposure trade)
    {
        if (trade.Contracts > MaximumQuantity)
        {
            return RiskRefusal.QuantityTooLarge;
        }

        if (Math.Max(trade.NetPremium, trade.GrossPremium) > MaximumPremiumPerTrade)
        {
            return RiskRefusal.PremiumTooLarge;
        }

        if (trade.UnderlyingNotional > MaximumNotionalPerTrade)
        {
            return RiskRefusal.NotionalTooLarge;
        }

        return trade.VegaPerVolatilityPoint > MaximumVegaPerVolatilityPointPerTrade ? RiskRefusal.VegaTooLarge : null;
    }

    public decimal AcceptableShareOf(TradeExposure trade) =>
        new[]
        {
            ShareWithin(trade.Contracts, MaximumQuantity),
            ShareWithin(Math.Max(trade.NetPremium, trade.GrossPremium), MaximumPremiumPerTrade),
            ShareWithin(trade.UnderlyingNotional, MaximumNotionalPerTrade),
            ShareWithin(trade.VegaPerVolatilityPoint, MaximumVegaPerVolatilityPointPerTrade),
        }.Min();

    private static decimal ShareWithin(decimal amount, decimal limit) => amount <= limit ? 1m : Math.Max(0m, limit / amount);
}

public sealed record DeskHalt(DateTimeOffset At, string DecidedBy, string Reason);

public sealed class QuotingDesk(DeskHalt? halt = null)
{
    public DeskHalt? Halt { get; private set; } = halt;

    public bool IsHalted => Halt is not null;

    public bool HaltQuoting(DateTimeOffset now, string decidedBy, string reason)
    {
        if (IsHalted)
        {
            return false;
        }

        var trimmedReason = reason.Trim();
        if (trimmedReason.Length is 0 or > QuoteStream.MaximumRejectionReasonLength)
        {
            throw new ArgumentException($"A halt gives a reason of at most {QuoteStream.MaximumRejectionReasonLength} characters.", nameof(reason));
        }

        Halt = new DeskHalt(now, decidedBy, trimmedReason);
        return true;
    }

    public bool ResumeQuoting()
    {
        var wasHalted = IsHalted;
        Halt = null;
        return wasHalted;
    }
}
