namespace Pricing.Entities;

public readonly record struct VenueTakerFee(double ShareOfTheUnderlying, double LargestShareOfThePremium)
{
    public static readonly VenueTakerFee OfAnUnknownVenue = new(0.0003, 0.125);

    public static VenueTakerFee Of(string? venue) =>
        venue switch
        {
            "binance" => new VenueTakerFee(0.0003, 0.1),
            "okx" => new VenueTakerFee(0.0003, 0.07),
            _ => OfAnUnknownVenue,
        };

    public double InDollars(double spot, double premium) => Math.Min(ShareOfTheUnderlying * spot, LargestShareOfThePremium * premium);
}
