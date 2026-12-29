namespace Pricing.Entities;

public sealed record OptionVenueOffer(string Venue, double Price, double Amount, decimal QuantityStep, IReadOnlyList<string> PremiumCurrencies, double FeeInDollars)
{
    private const int QuantityDecimals = 8;

    public bool IsTradable => Price > 0 && Amount > 0 && QuantityStep > 0m && double.IsFinite(FeeInDollars);

    public decimal ShownQuantity => decimal.Round((decimal)Amount, QuantityDecimals);
}

public sealed record OptionRouteShare(string Venue, decimal Quantity, double Price, double FeesInDollars, IReadOnlyList<string> PremiumCurrencies);

public sealed record OptionRoute(bool IsToBuy, IReadOnlyList<OptionRouteShare> Shares, decimal QuantityWithoutVenue)
{
    public decimal Quantity => Shares.Sum(share => share.Quantity);

    public double FeesInDollars => Shares.Sum(share => share.FeesInDollars);

    public double? AveragePrice => Quantity > 0 ? Shares.Sum(share => (double)share.Quantity * share.Price) / (double)Quantity : null;

    public double CostInDollars => FeesInDollars + ((IsToBuy ? 1 : -1) * Shares.Sum(share => (double)share.Quantity * share.Price));

    public static OptionRoute CheapestFor(bool isToBuy, decimal quantity, IEnumerable<OptionVenueOffer> offers)
    {
        var tradable = offers.Where(offer => offer.IsTradable);
        var cheapestFirst = isToBuy
            ? tradable.OrderBy(offer => offer.Price + offer.FeeInDollars)
            : tradable.OrderByDescending(offer => offer.Price - offer.FeeInDollars);
        var left = Math.Max(quantity, 0m);
        var shares = new List<OptionRouteShare>();
        foreach (var offer in cheapestFirst)
        {
            var taken = WholeSteps(Math.Min(left, offer.ShownQuantity), offer.QuantityStep);
            if (taken > 0m)
            {
                shares.Add(new OptionRouteShare(offer.Venue, taken, offer.Price, (double)taken * offer.FeeInDollars, offer.PremiumCurrencies));
                left -= taken;
            }
        }

        return new OptionRoute(isToBuy, shares, left);
    }

    public static OptionRoute? BestSingleVenueFor(bool isToBuy, decimal quantity, IEnumerable<OptionVenueOffer> offers) =>
        offers
            .Select(offer => CheapestFor(isToBuy, quantity, [offer]))
            .Where(route => route.QuantityWithoutVenue == 0m)
            .MinBy(route => route.CostInDollars);

    private static decimal WholeSteps(decimal quantity, decimal step) => decimal.Floor(quantity / step) * step;
}
