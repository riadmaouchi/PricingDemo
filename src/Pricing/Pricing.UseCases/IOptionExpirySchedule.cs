namespace Pricing.UseCases;

public interface IOptionExpirySchedule
{
    DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate);
}
