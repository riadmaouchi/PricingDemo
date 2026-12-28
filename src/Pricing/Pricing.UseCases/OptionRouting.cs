using Pricing.Entities;

namespace Pricing.UseCases;

public sealed record OptionRouting(OptionRoute Route, OptionRoute? BestSingleVenue)
{
    public double? SavedInDollars =>
        BestSingleVenue is { } best && Route.QuantityWithoutVenue == 0m ? best.CostInDollars - Route.CostInDollars : null;
}
