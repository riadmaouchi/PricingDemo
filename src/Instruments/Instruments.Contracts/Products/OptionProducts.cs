namespace Instruments.Contracts.Products;

public static class OptionProducts
{
    public static readonly OptionProduct CryptoOption = new(new TimeOnly(8, 0), "Etc/UTC");
    public static readonly OptionProduct NewYorkIndexOption = new(new TimeOnly(16, 0), "America/New_York");

    private static readonly Dictionary<string, OptionProduct> ByUnderlying = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SPX"] = NewYorkIndexOption,
    };

    public static OptionProduct Of(string underlyingSymbol) => ByUnderlying.GetValueOrDefault(underlyingSymbol.Trim(), CryptoOption);
}
