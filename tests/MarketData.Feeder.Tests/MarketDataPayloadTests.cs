using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarketData.Contracts;
using Messaging;

namespace MarketData.Feeder.Tests;

public sealed class MarketDataPayloadTests
{
    private static readonly DateTimeOffset QuotedAt = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Market_data_topics_travel_as_message_pack_and_come_back_identical()
    {
        var tick = new OptionChainQuotesTick(
            "BTC",
            new DateOnly(2026, 12, 25),
            "deribit",
            QuotedAt,
            [
                new ListedOptionQuoteLine("BTC-25DEC26-60000-C", 60_000m, "Call", 0.0415m, 0.0425m, 0.042m, 0.5512, 12.5m, 8.1m, QuotedAt.AddMilliseconds(3)),
                new ListedOptionQuoteLine("BTC-25DEC26-60000-P", 60_000m, "Put", null, 0.031m, null, null),
            ],
            60_300.5m,
            60_000m,
            IsForwardFuturesPrice: true);
        var spot = new VenueSpotTick("BTC", "kraken", 58_782.7, QuotedAt);
        var quotesSerializer = MessageSerializers.Of(MarketDataPayloadTestsJsonContext.Default).For(MarketDataTopics.OptionChainQuotes);
        var spotSerializer = MessageSerializers.Of(MarketDataPayloadTestsJsonContext.Default).For(MarketDataTopics.VenueSpotTicks);

        var quotesPayload = quotesSerializer.Serialize(tick);
        var receivedTick = quotesSerializer.Deserialize<OptionChainQuotesTick>(quotesPayload);
        var receivedSpot = spotSerializer.Deserialize<VenueSpotTick>(spotSerializer.Serialize(spot));

        quotesSerializer.ShouldBeOfType<MessagePackMessageSerializer>();
        spotSerializer.ShouldBeOfType<MessagePackMessageSerializer>();
        (receivedTick with { Quotes = [] }).ShouldBe(tick with { Quotes = [] });
        receivedTick.Quotes.ShouldBe(tick.Quotes);
        receivedSpot.ShouldBe(spot);
        Encoding.UTF8.GetString(quotesPayload).ShouldNotContain("\"underlyingSymbol\"");
        var withoutForward = quotesSerializer.Deserialize<OptionChainQuotesTick>(quotesSerializer.Serialize(tick with { ForwardPrice = null, ForwardIndexPrice = null, IsForwardFuturesPrice = false }));
        (withoutForward.ForwardPrice, withoutForward.ForwardIndexPrice, withoutForward.IsForwardFuturesPrice).ShouldBe((null, null, false));
    }

    [Fact]
    public void Durable_business_events_stay_readable_json()
    {
        var durable = new Topic("quoting.trades-executed", DeliveryGuarantee.Durable);
        var payload = MessageSerializers.Of(MarketDataPayloadTestsJsonContext.Default).For(durable).Serialize(new VenueSpotTick("BTC", "kraken", 58_782.7, QuotedAt));

        MessageSerializers.Of(MarketDataPayloadTestsJsonContext.Default).For(durable).ShouldBeOfType<JsonMessageSerializer>();
        Encoding.UTF8.GetString(payload).ShouldContain("\"underlyingSymbol\":\"BTC\"");
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(VenueSpotTick))]
internal sealed partial class MarketDataPayloadTestsJsonContext : JsonSerializerContext;
