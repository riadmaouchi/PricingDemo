namespace Instruments.Contracts.Products;

public static class OptionProducts
{
    public static readonly OptionProduct CryptoOption = new(new TimeOnly(8, 0), "Etc/UTC");
    public static readonly OptionProduct NewYorkIndexOption = new(new TimeOnly(16, 0), "America/New_York", new NewYorkStockExchangeCalendar(), FollowedStrikeStep: 25m, ContractMultiplier: 100m);

    public static IReadOnlyDictionary<string, OptionProduct> NamedByUnderlying { get; } = new Dictionary<string, OptionProduct>(StringComparer.OrdinalIgnoreCase)
    {
        ["SPX"] = NewYorkIndexOption,
    };

    public static OptionProduct Of(string underlyingSymbol) => NamedByUnderlying.GetValueOrDefault(underlyingSymbol.Trim(), CryptoOption);
}
