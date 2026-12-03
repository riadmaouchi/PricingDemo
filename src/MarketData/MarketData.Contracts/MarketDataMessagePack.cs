using MessagePack;
using MessagePack.Formatters;

[assembly: MessagePackKnownFormatter(typeof(InterfaceReadOnlyListFormatter<MarketData.Contracts.ListedOptionQuoteLine>))]

namespace MarketData.Contracts;

public static class MarketDataMessagePack
{
    public static IFormatterResolver Formatters => GeneratedMessagePackResolver.Instance;
}
