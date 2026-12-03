using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Instruments.Contracts;
using MarketData.Contracts;
using MessagePack;
using MessagePack.Resolvers;
using Quoting.Contracts;

namespace Messaging.Tests;

public static class WireValuesArbitrary
{
    private static Gen<decimal> Price() =>
        from units in Gen.Choose(0, 2_000_000)
        from scale in Gen.Choose(0, 8)
        select units / (decimal)Math.Pow(10, scale);

    private static Gen<decimal?> MaybePrice() => Gen.Frequency((1, Gen.Constant<decimal?>(null)), (4, Price().Select(price => (decimal?)price)));

    private static Gen<DateTimeOffset> Instant() =>
        from milliseconds in Gen.Choose(0, int.MaxValue)
        from offsetHours in Gen.Choose(-12, 14)
        select new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMilliseconds(milliseconds * 7.0).ToOffset(TimeSpan.FromHours(offsetHours));

    private static Gen<string> Symbol() =>
        from length in Gen.Choose(1, 24)
        from characters in Gen.Elements("ABCXYZ0189-_/:éü\"\\ ".ToCharArray()).ArrayOf(length)
        select new string(characters);

    public static Arbitrary<OptionChainQuotesTick> Chains() =>
        (from underlying in Symbol()
         from expiryDays in Gen.Choose(0, 3_000)
         from venue in Symbol()
         from quotedAt in Instant()
         from count in Gen.Choose(0, 12)
         from lines in (
             from symbol in Symbol()
             from strike in Price()
             from right in Gen.Elements("Call", "Put")
             from bid in MaybePrice()
             from ask in MaybePrice()
             from mark in MaybePrice()
             from volatility in Gen.Frequency((1, Gen.Constant<double?>(null)), (4, Gen.Choose(1, 30_000).Select(basisPoints => (double?)(basisPoints / 10_000.0))))
             from bidAmount in MaybePrice()
             from lineQuotedAt in Gen.Frequency((1, Gen.Constant<DateTimeOffset?>(null)), (4, Instant().Select(instant => (DateTimeOffset?)instant)))
             select new ListedOptionQuoteLine(symbol, strike, right, bid, ask, mark, volatility, bidAmount, null, lineQuotedAt)).ArrayOf(count)
         select new OptionChainQuotesTick(underlying, new DateOnly(2026, 1, 1).AddDays(expiryDays), venue, quotedAt, lines))
        .ToArbitrary();

    public static Arbitrary<TradeExecuted> Trades() =>
        (from client in Symbol()
         from underlying in Symbol()
         from strike in Price()
         from quantity in Price()
         from price in Price()
         from version in Gen.Choose(0, int.MaxValue)
         from executedAt in Instant()
         from side in Gen.Elements("Buy", "Sell")
         select new TradeExecuted(Guid.NewGuid(), Guid.NewGuid(), client, Guid.NewGuid(), underlying, new DateOnly(2027, 3, 26), strike, "Put", side, quantity, price, version, executedAt))
        .ToArbitrary();

    public static Arbitrary<OptionChainRevised> Revisions() =>
        (from underlying in Symbol()
         from added in Gen.Choose(0, 5_000)
         from revisedAt in Instant()
         select new OptionChainRevised(underlying, new DateOnly(2026, 12, 25), added, added / 2, added / 3, added / 4, revisedAt))
        .ToArbitrary();
}

public sealed class WireFormatProperties
{
    private static readonly MessagePackSerializerOptions PreviousMessagePack = MessagePackSerializerOptions.Standard.WithResolver(ContractlessStandardResolver.Instance);
    private static readonly JsonSerializerOptions PreviousJson = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly MessagePackMessageSerializer messagePack = new([MarketDataMessagePack.Formatters]);
    private readonly JsonMessageSerializer json = new([InstrumentsMessagesJsonContext.Default, QuotingMessagesJsonContext.Default]);

    [Property(Arbitrary = [typeof(WireValuesArbitrary)], MaxTest = 300)]
    public void Any_chain_is_written_as_replicas_without_generated_formatters_write_it_and_read_back_unchanged(OptionChainQuotesTick chain)
    {
        var written = messagePack.Serialize(chain);

        written.ShouldBe(MessagePackSerializer.Serialize(chain, PreviousMessagePack));
        var read = messagePack.Deserialize<OptionChainQuotesTick>(written);
        read.Quotes.ShouldBe(chain.Quotes);
        (read with { Quotes = chain.Quotes }).ShouldBe(chain);
    }

    [Property(Arbitrary = [typeof(WireValuesArbitrary)], MaxTest = 300)]
    public void Any_trade_keeps_its_json_and_reads_back_unchanged(TradeExecuted trade)
    {
        var written = json.Serialize(trade);

        Encoding.UTF8.GetString(written).ShouldBe(JsonSerializer.Serialize(trade, PreviousJson));
        json.Deserialize<TradeExecuted>(written).ShouldBe(trade);
    }

    [Property(Arbitrary = [typeof(WireValuesArbitrary)], MaxTest = 300)]
    public void Any_revised_chain_keeps_its_json_and_reads_back_unchanged(OptionChainRevised revision)
    {
        var written = json.Serialize(revision);

        Encoding.UTF8.GetString(written).ShouldBe(JsonSerializer.Serialize(revision, PreviousJson));
        json.Deserialize<OptionChainRevised>(written).ShouldBe(revision);
    }
}
