using System.Globalization;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public readonly record struct DeribitOptionInstrument(string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, QuotedOptionRight Right)
{
    public static bool TryParse(string instrumentName, out DeribitOptionInstrument instrument)
    {
        instrument = default;
        var parts = instrumentName.Split('-');
        if (parts.Length != 4
            || !DateOnly.TryParseExact(parts[1], "dMMMyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiryDate)
            || !decimal.TryParse(parts[2].Replace('d', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var strike))
        {
            return false;
        }

        QuotedOptionRight? right = parts[3] switch
        {
            "C" => QuotedOptionRight.Call,
            "P" => QuotedOptionRight.Put,
            _ => null,
        };
        if (right is null)
        {
            return false;
        }

        var underlyingSymbol = parts[0].Split('_')[0];
        instrument = new DeribitOptionInstrument(underlyingSymbol, expiryDate, strike, right.Value);
        return true;
    }
}
