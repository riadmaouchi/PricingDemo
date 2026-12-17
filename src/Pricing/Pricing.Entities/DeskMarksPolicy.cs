namespace Pricing.Entities;

public enum DeskMarksRefusal
{
    ChangeTooLarge,
    ReasonRequired,
    ReasonTooLong,
}

public sealed record DeskMarksPolicy(double ReasonThresholdInPoints, double MaximumChangeInPoints, TimeSpan Lifetime)
{
    public const int MaximumReasonLength = 200;

    public static readonly DeskMarksPolicy Default = new(2, 10, TimeSpan.FromHours(24));

    public static double ChangeInPoints(DeskVolatilityMarks current, DeskVolatilityMarks next) =>
        Math.Round(Math.Max(Math.Abs(next.AtTheMoneyShift - current.AtTheMoneyShift), Math.Abs(next.SkewShift - current.SkewShift)), 9);

    public bool IsLarge(DeskVolatilityMarks current, DeskVolatilityMarks next) => ChangeInPoints(current, next) > ReasonThresholdInPoints;

    public DeskMarksRefusal? RefusalOf(DeskVolatilityMarks current, DeskVolatilityMarks next, string? reason)
    {
        if (reason?.Trim().Length > MaximumReasonLength)
        {
            return DeskMarksRefusal.ReasonTooLong;
        }

        if (next.IsNeutral)
        {
            return null;
        }

        if (ChangeInPoints(current, next) > MaximumChangeInPoints)
        {
            return DeskMarksRefusal.ChangeTooLarge;
        }

        return IsLarge(current, next) && string.IsNullOrWhiteSpace(reason) ? DeskMarksRefusal.ReasonRequired : null;
    }

    public bool HasExpired(DeskVolatilityMarks marks, DateTimeOffset changedAt, DateTimeOffset now) => !marks.IsNeutral && now - changedAt >= Lifetime;
}
