using Instruments.Contracts;
using Instruments.Entities;

namespace Instruments.Api;

public static class OptionContractDescriptionMapping
{
    public static OptionContractDescription ToDescription(this OptionContract contract) =>
        new(
            contract.Id,
            contract.Symbol,
            contract.UnderlyingSymbol,
            contract.Right == OptionRight.Call ? OptionRightDescription.Call : OptionRightDescription.Put,
            contract.Strike,
            contract.ExpiryDate,
            [.. contract.VenueListings.Select(ToDescription)]);

    public static VenueListingDescription ToDescription(this VenueListing listing) =>
        new(
            listing.Venue,
            listing.VenueSymbol,
            listing.PremiumCurrency,
            listing.ContractMultiplier,
            listing.MinimumQuantity,
            listing.TickSizes.BaseTickSize,
            [.. listing.TickSizes.Steps.Select(step => new TickSizeStepDescription(step.FromPrice, step.TickSize))],
            listing.DelistedAt);
}
