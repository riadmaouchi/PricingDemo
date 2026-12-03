using System.Globalization;

namespace Pricing.Entities;

public readonly record struct OptionChainKey(string UnderlyingSymbol, DateOnly ExpiryDate)
{
    private const char Separator = '|';
    private const string ExpiryDateFormat = "yyyy-MM-dd";

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{UnderlyingSymbol}{Separator}{ExpiryDate.ToString(ExpiryDateFormat, CultureInfo.InvariantCulture)}");

    public static OptionChainKey Parse(string value)
    {
        var separatorIndex = value.IndexOf(Separator, StringComparison.Ordinal);
        if (separatorIndex <= 0)
        {
            throw new FormatException($"Option chain key {value} must be formatted as UNDERLYING|yyyy-MM-dd.");
        }

        return new OptionChainKey(
            value[..separatorIndex],
            DateOnly.ParseExact(value.AsSpan(separatorIndex + 1), ExpiryDateFormat, CultureInfo.InvariantCulture));
    }
}
