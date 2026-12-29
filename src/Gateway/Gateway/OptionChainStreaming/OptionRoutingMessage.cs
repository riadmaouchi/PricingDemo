using System.Globalization;
using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public sealed record OptionRouteShareMessage(string Venue, string Quantity, double Price, double FeesInDollars, string[] PremiumCurrencies);

public sealed record OptionRouteMessage(
    string Quantity,
    string QuantityWithoutVenue,
    double? AveragePrice,
    double FeesInDollars,
    OptionRouteShareMessage[] Shares)
{
    public static OptionRouteMessage Of(OptionRouteReading route) =>
        new(
            Invariant(route.Quantity),
            Invariant(route.QuantityWithoutVenue),
            route.AveragePrice,
            route.FeesInDollars,
            [.. route.Shares.Select(share => new OptionRouteShareMessage(share.Venue, Invariant(share.Quantity), share.Price, share.FeesInDollars, share.PremiumCurrencies))]);

    private static string Invariant(decimal quantity) => quantity.ToString(CultureInfo.InvariantCulture);
}

public sealed record OptionRoutingMessage(OptionRouteMessage Route, OptionRouteMessage? BestSingleVenue, double? SavedInDollars)
{
    public static OptionRoutingMessage Of(OptionRoutingReading routing) =>
        new(OptionRouteMessage.Of(routing.Route), routing.BestSingleVenue is { } best ? OptionRouteMessage.Of(best) : null, routing.SavedInDollars);
}
