namespace Pricing.Entities;

public readonly record struct SpotQuote(double Price, DateTimeOffset QuotedAt);
