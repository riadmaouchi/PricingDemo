namespace Pricing.Contracts;

public static class OptionMarketVenues
{
    public static readonly string[] Names = ["deribit", "binance", "bybit", "okx"];

    public static int CodeOf(string venue) => Array.IndexOf(Names, venue);
}
