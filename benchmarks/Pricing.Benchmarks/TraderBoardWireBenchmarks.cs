using BenchmarkDotNet.Attributes;
using Gateway.OptionChainStreaming;
using MessagePack;
using MessagePack.Resolvers;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.Grains;
using Pricing.UseCases;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class TraderBoardWireBenchmarks
{
    private static readonly MessagePackSerializerOptions SignalRMessagePackOptions = MessagePackSerializerOptions.Standard.WithResolver(ContractlessStandardResolver.Instance);
    private static readonly DateTimeOffset ValuationTime = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private OptionChainTheoreticalValuesUpdate firstUpdate = null!;
    private OptionChainTheoreticalValuesUpdate updateAfterSpotMove = null!;
    private OptionChainComposition composition = null!;
    private TraderBoardDiffer traderDiffer = null!;
    private bool sendSpotMove;

    [Params(500)]
    public int StrikeCount { get; set; }

    [GlobalSetup]
    public void RevalueChainTwice()
    {
        var listedOptions = Enumerable.Range(0, StrikeCount)
            .SelectMany(index => new[]
            {
                new ListedOption(Guid.NewGuid(), OptionRight.Call, 30_000 + (index * 100)),
                new ListedOption(Guid.NewGuid(), OptionRight.Put, 30_000 + (index * 100)),
            })
            .ToArray();
        var sheet = new OptionChainPricingSheet(
            new OptionChain(new OptionChainKey("BTC", new DateOnly(2026, 12, 25)), listedOptions, OptionChain.DefaultExpiryCutoff),
            new UnderlyingPricingParameters(0.55, 0.04, 0, 1),
            TimeSpan.FromSeconds(5));
        sheet.QuoteSpot(new SpotQuote(60_000, ValuationTime));
        firstUpdate = sheet.ToUpdate(sheet.Revalue(ValuationTime)!);
        sheet.QuoteSpot(new SpotQuote(60_012, ValuationTime.AddMilliseconds(100)));
        updateAfterSpotMove = sheet.ToUpdate(sheet.Revalue(ValuationTime.AddMilliseconds(100))!);
        composition = firstUpdate.ToBoard(null).Composition;
        traderDiffer = new TraderBoardDiffer(TimeProvider.System, TimeSpan.FromDays(1));
        var measuringDiffer = new TraderBoardDiffer(TimeProvider.System, TimeSpan.FromDays(1));
        var snapshotBytes = MessagePackSerializer.Serialize(measuringDiffer.DescribeForTrader(firstUpdate.ToBoard(composition)), SignalRMessagePackOptions).Length;
        var deltaMessage = measuringDiffer.DescribeForTrader(updateAfterSpotMove.ToBoard(composition));
        var deltaBytes = MessagePackSerializer.Serialize(deltaMessage, SignalRMessagePackOptions).Length;
        Console.WriteLine($"// wire bytes per full board update: {SerializedSizeOfFullBoards()}");
        Console.WriteLine($"// wire bytes of first snapshot: {snapshotBytes}");
        Console.WriteLine($"// wire bytes of delta after spot move: {deltaBytes} ({deltaMessage.ChangedOptionIndices.Length} of {composition.OptionCount} options changed)");
        traderDiffer.DescribeForTrader(firstUpdate.ToBoard(composition));
    }

    [Benchmark(Baseline = true)]
    public byte[] SendFullBoardOnEveryRevaluation() =>
        MessagePackSerializer.Serialize(updateAfterSpotMove.ToBoard(null), SignalRMessagePackOptions);

    [Benchmark]
    public byte[] SendSnapshotThenDisplayedChangesOnly()
    {
        sendSpotMove = !sendSpotMove;
        var update = sendSpotMove ? updateAfterSpotMove : firstUpdate;
        return MessagePackSerializer.Serialize(traderDiffer.DescribeForTrader(update.ToBoard(composition)), SignalRMessagePackOptions);
    }

    private int SerializedSizeOfFullBoards() =>
        MessagePackSerializer.Serialize(firstUpdate.ToBoard(null), SignalRMessagePackOptions).Length;
}
