namespace Instruments.Entities;

public sealed record ListedVenueOption(decimal Strike, OptionRight Right, VenueListing Listing);
