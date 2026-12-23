using MarketData.Contracts;
using MessagePack;
using MessagePack.Resolvers;

namespace Messaging.Tests;

public sealed class MarketDataWireCompatibilityTests
{
    private static readonly MessagePackSerializerOptions PreviousReplicas = MessagePackSerializerOptions.Standard.WithResolver(ContractlessStandardResolver.Instance);
    private static readonly DateTimeOffset QuotedAt = new(2026, 12, 1, 14, 30, 0, 250, TimeSpan.Zero);

    private static readonly OptionChainQuotesTick Chain = new(
        "BTC",
        new DateOnly(2026, 12, 25),
        "deribit",
        QuotedAt,
        [
            new ListedOptionQuoteLine("BTC-25DEC26-60000-C", 60_000m, "Call", 0.0415m, 0.0425m, 0.042m, 0.5512, 12.5m, 8.1m, QuotedAt),
            new ListedOptionQuoteLine("BTC-25DEC26-60000-P", 60_000m, "Put", null, 0.0125m, 0.012m, null),
        ]);

    private static readonly VenueSpotTick Spot = new("BTC", "binance", 60_571.9, QuotedAt);

    private readonly MessagePackMessageSerializer serializer = new([MarketDataMessagePack.Formatters]);

    [Fact]
    public void Generated_formatters_serve_every_market_data_type_without_building_a_formatter_at_run_time()
    {
        MarketDataMessagePack.Formatters.GetFormatter<OptionChainQuotesTick>().ShouldNotBeNull();
        MarketDataMessagePack.Formatters.GetFormatter<VenueTradedSecond>().ShouldNotBeNull();
        MarketDataMessagePack.Formatters.GetFormatter<ListedOptionQuoteLine>().ShouldNotBeNull();
        MarketDataMessagePack.Formatters.GetFormatter<IReadOnlyList<ListedOptionQuoteLine>>().ShouldNotBeNull();
        MarketDataMessagePack.Formatters.GetFormatter<VenueSpotTick>().ShouldNotBeNull();
    }

    [Fact]
    public void A_chain_is_written_byte_for_byte_as_replicas_without_generated_formatters_write_it() =>
        serializer.Serialize(Chain).ShouldBe(MessagePackSerializer.Serialize(Chain, PreviousReplicas, TestContext.Current.CancellationToken));

    [Fact]
    public void A_spot_tick_is_written_byte_for_byte_as_replicas_without_generated_formatters_write_it() =>
        serializer.Serialize(Spot).ShouldBe(MessagePackSerializer.Serialize(Spot, PreviousReplicas, TestContext.Current.CancellationToken));

    [Fact]
    public void Ticks_written_by_either_version_are_read_back_by_the_other()
    {
        var readByNew = serializer.Deserialize<OptionChainQuotesTick>(MessagePackSerializer.Serialize(Chain, PreviousReplicas, TestContext.Current.CancellationToken));
        var readByPrevious = MessagePackSerializer.Deserialize<VenueSpotTick>(serializer.Serialize(Spot), PreviousReplicas, TestContext.Current.CancellationToken);

        readByNew.Quotes.ShouldBe(Chain.Quotes);
        (readByNew with { Quotes = Chain.Quotes }).ShouldBe(Chain);
        readByPrevious.ShouldBe(Spot);
    }
}
