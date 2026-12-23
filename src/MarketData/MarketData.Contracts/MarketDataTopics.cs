using Messaging;

namespace MarketData.Contracts;

public static class MarketDataTopics
{
    public static readonly Topic VenueSpotTicks = new("market-data.venue-spot-ticks", DeliveryGuarantee.LatestValueOnly, PayloadFormat.MessagePack);

    public static readonly Topic VenueTradedVolume = new("market-data.venue-traded-volume", DeliveryGuarantee.LatestValueOnly, PayloadFormat.MessagePack);

    public static readonly Topic OptionChainQuotes = new("market-data.option-chain-quotes", DeliveryGuarantee.LatestValueOnly, PayloadFormat.MessagePack);

    public static Topic OptionChainQuotesOfPartition(int partition) =>
        new($"{OptionChainQuotes.Name}.p{partition:D3}", DeliveryGuarantee.LatestValueOnly, PayloadFormat.MessagePack);
}

public static class OptionChainQuotesHeaders
{
    public const string Venue = "market-data-venue";
    public const string Chain = "market-data-chain";
    public const string NewestQuote = "market-data-newest-quote";
}
