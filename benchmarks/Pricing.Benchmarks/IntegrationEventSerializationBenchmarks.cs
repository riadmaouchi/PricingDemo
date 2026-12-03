using System.Text.Json;
using System.Text.Json.Serialization;
using BenchmarkDotNet.Attributes;
using MarketData.Contracts;
using MessagePack;
using MessagePack.Resolvers;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class IntegrationEventSerializationBenchmarks
{
    private static readonly MessagePackSerializerOptions MessagePackOptions = MessagePackSerializerOptions.Standard.WithResolver(ContractlessStandardResolver.Instance);
    private static readonly DateTimeOffset QuotedAt = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    private static readonly JsonSerializerOptions ReflectionJsonOptions = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly MessagePackSerializerOptions GeneratedMessagePackOptions = MessagePackSerializerOptions.Standard.WithResolver(StandardResolver.Instance);
    private OptionChainQuotesTick tick = null!;
    private byte[] reflectionJsonPayload = [];
    private byte[] sourceGeneratedJsonPayload = [];
    private byte[] messagePackPayload = [];

    [Params(100, 300)]
    public int QuoteCount { get; set; }

    [GlobalSetup]
    public void QuoteAVenueChain()
    {
        tick = new OptionChainQuotesTick(
            "BTC",
            new DateOnly(2026, 12, 25),
            "deribit",
            QuotedAt,
            [
                .. Enumerable.Range(0, QuoteCount).Select(index => QuoteLineOf(index, StrikeOf(index))),
            ]);

        reflectionJsonPayload = JsonSerializer.SerializeToUtf8Bytes(tick, ReflectionJsonOptions);
        sourceGeneratedJsonPayload = JsonSerializer.SerializeToUtf8Bytes(tick, IntegrationEventsJsonContext.Default.OptionChainQuotesTick);
        messagePackPayload = MessagePackSerializer.Serialize(tick, MessagePackOptions);
        Console.WriteLine($"// payload bytes for {QuoteCount} quotes: reflection JSON {reflectionJsonPayload.Length}, source-generated JSON {sourceGeneratedJsonPayload.Length}, MessagePack {messagePackPayload.Length}");
    }

    private static int StrikeOf(int index)
    {
        var strikeStep = index >> 1;
        return 60_000 + (strikeStep * 1_000);
    }

    private static ListedOptionQuoteLine QuoteLineOf(int index, int strike) =>
        new(
            $"BTC-25DEC26-{strike}-{(index % 2 == 0 ? "C" : "P")}",
            strike,
            index % 2 == 0 ? "Call" : "Put",
            0.0415m + (index * 0.0005m),
            0.0425m + (index * 0.0005m),
            0.042m + (index * 0.0005m),
            0.5512 + (index * 0.0001),
            12.5m,
            8.1m,
            QuotedAt.AddMilliseconds(index));

    [Benchmark(Baseline = true)]
    public byte[] SerializeWithReflectionJson() => JsonSerializer.SerializeToUtf8Bytes(tick, ReflectionJsonOptions);

    [Benchmark]
    public byte[] SerializeWithGeneratedMessagePackFormatters() => MessagePackSerializer.Serialize(tick, GeneratedMessagePackOptions);

    [Benchmark]
    public byte[] SerializeWithSourceGeneratedJson() => JsonSerializer.SerializeToUtf8Bytes(tick, IntegrationEventsJsonContext.Default.OptionChainQuotesTick);

    [Benchmark]
    public byte[] SerializeWithMessagePack() => MessagePackSerializer.Serialize(tick, MessagePackOptions);

    [Benchmark]
    public OptionChainQuotesTick DeserializeWithReflectionJson() =>
        JsonSerializer.Deserialize<OptionChainQuotesTick>(reflectionJsonPayload, ReflectionJsonOptions)!;

    [Benchmark]
    public OptionChainQuotesTick DeserializeWithGeneratedMessagePackFormatters() => MessagePackSerializer.Deserialize<OptionChainQuotesTick>(messagePackPayload, GeneratedMessagePackOptions);

    [Benchmark]
    public OptionChainQuotesTick DeserializeWithSourceGeneratedJson() =>
        JsonSerializer.Deserialize(sourceGeneratedJsonPayload, IntegrationEventsJsonContext.Default.OptionChainQuotesTick)!;

    [Benchmark]
    public OptionChainQuotesTick DeserializeWithMessagePack() => MessagePackSerializer.Deserialize<OptionChainQuotesTick>(messagePackPayload, MessagePackOptions);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(OptionChainQuotesTick))]
internal sealed partial class IntegrationEventsJsonContext : JsonSerializerContext;
