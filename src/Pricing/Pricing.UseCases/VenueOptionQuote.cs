using Pricing.Entities;

namespace Pricing.UseCases;

public readonly record struct VenueOptionQuote(double Strike, OptionRight Right, OptionMarketQuote Quote);
