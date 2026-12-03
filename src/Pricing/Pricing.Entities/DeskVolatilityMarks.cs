namespace Pricing.Entities;

public readonly record struct DeskVolatilityMarks(double AtTheMoneyShift, double SkewShift)
{
    public const double MaximumAtTheMoneyShift = 30;
    public const double MaximumSkewShift = 20;
    public const double SkewMoneynessStep = 0.10;
    public const double LowestDeskVolatility = 0.01;

    public static DeskVolatilityMarks Neutral => default;

    public bool IsNeutral => AtTheMoneyShift == 0 && SkewShift == 0;

    public bool IsValid =>
        double.IsFinite(AtTheMoneyShift) && Math.Abs(AtTheMoneyShift) <= MaximumAtTheMoneyShift
        && double.IsFinite(SkewShift) && Math.Abs(SkewShift) <= MaximumSkewShift;

    public double VolatilityOf(double marketVolatility, double logMoneyness) =>
        Math.Max(LowestDeskVolatility, marketVolatility + ((AtTheMoneyShift + (SkewShift * logMoneyness / SkewMoneynessStep)) / 100));
}
