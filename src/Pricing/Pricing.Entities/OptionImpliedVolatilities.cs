namespace Pricing.Entities;

public readonly record struct OptionImpliedVolatilities(double Bid, double Mid, double Ask)
{
    public static readonly OptionImpliedVolatilities Unknown = new(double.NaN, double.NaN, double.NaN);
}
