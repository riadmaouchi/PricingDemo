namespace Pricing.Entities;

public readonly record struct ListedOption(Guid OptionId, OptionRight Right, double Strike, PremiumTickSchedule? Ticks = null, IReadOnlyList<VenueTradingTerms>? VenueTerms = null);
