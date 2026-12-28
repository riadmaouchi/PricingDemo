using Pricing.Entities;

namespace Pricing.UseCases;

public sealed record OptionRouting(OptionRoute Route, OptionRoute? BestSingleVenue);
