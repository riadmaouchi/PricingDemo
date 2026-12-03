namespace Quoting.Entities;

public enum RiskRefusal
{
    DeskHalted,
    QuantityTooLarge,
    TooManyOpenStreams,
    PremiumTooLarge,
}

public sealed record DeskRiskLimits(decimal MaximumQuantity, decimal MaximumPremiumPerTrade, int MaximumOpenStreamsPerClient)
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

    public RiskRefusal? RefusalOfTrade(decimal quantity, decimal price) =>
        Math.Abs(price) * quantity > MaximumPremiumPerTrade ? RiskRefusal.PremiumTooLarge : null;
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
