using System.Globalization;

namespace Pricing.Contracts;

public static class OptionChainGrainKey
{
    public static string For(string underlyingSymbol, DateOnly expiryDate) =>
        string.Create(CultureInfo.InvariantCulture, $"{underlyingSymbol.Trim().ToUpperInvariant()}|{expiryDate:yyyy-MM-dd}");
}
