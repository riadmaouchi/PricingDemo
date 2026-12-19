namespace Gateway.OptionChainStreaming;

public sealed class TraderBoardDiffer(TimeProvider timeProvider, TimeSpan snapshotRefreshInterval)
{
    private readonly List<int> changedOptionIndices = [];
    private OptionChainComposition? sentComposition;
    private double[][] sentMeasures = [];
    private long sentSequence;
    private DateTimeOffset lastSnapshotSentAt;

    public TraderBoardMessage DescribeForTrader(OptionChainBoard board)
    {
        var now = timeProvider.GetUtcNow();
        return sentComposition is null || !ReferenceEquals(sentComposition, board.Composition) || now - lastSnapshotSentAt >= snapshotRefreshInterval
            ? DescribeSnapshot(board, now)
            : DescribeDelta(board);
    }

    private TraderBoardMessage DescribeSnapshot(OptionChainBoard board, DateTimeOffset now)
    {
        sentComposition = board.Composition;
        sentMeasures = [.. board.Measures.Select(values => (double[])values.Clone())];
        lastSnapshotSentAt = now;
        var baseSequence = sentSequence;
        sentSequence = board.Sequence;
        return Describe(TraderBoardMessageKind.Snapshot, board, baseSequence, board.Composition, TraderBoardMeasures.Names, [], board.Measures);
    }

    private TraderBoardMessage DescribeDelta(OptionChainBoard board)
    {
        changedOptionIndices.Clear();
        var optionCount = board.Composition.OptionCount;
        for (var index = 0; index < optionCount; index++)
        {
            if (DisplayedValuesChanged(board, index))
            {
                changedOptionIndices.Add(index);
            }
        }

        var changedCount = changedOptionIndices.Count;
        var measures = new double[board.Measures.Length][];
        for (var measure = 0; measure < measures.Length; measure++)
        {
            var current = board.Measures[measure];
            var sent = sentMeasures[measure];
            var changed = new double[changedCount];
            for (var position = 0; position < changedCount; position++)
            {
                var index = changedOptionIndices[position];
                changed[position] = sent[index] = current[index];
            }

            measures[measure] = changed;
        }

        var baseSequence = sentSequence;
        sentSequence = board.Sequence;
        return Describe(TraderBoardMessageKind.Delta, board, baseSequence, null, null, [.. changedOptionIndices], measures);
    }

    private bool DisplayedValuesChanged(OptionChainBoard board, int index)
    {
        var tickSize = board.Measures[TraderBoardMeasures.TickSizeMeasure][index];
        for (var measure = 0; measure < board.Measures.Length; measure++)
        {
            if (TraderBoardMeasures.DisplayChanged(sentMeasures[measure][index], board.Measures[measure][index], TraderBoardMeasures.All[measure].ToleranceAt(tickSize)))
            {
                return true;
            }
        }

        return false;
    }

    private static TraderBoardMessage Describe(
        TraderBoardMessageKind kind,
        OptionChainBoard board,
        long baseSequence,
        OptionChainComposition? composition,
        string[]? measureNames,
        int[] changedOptionIndices,
        double[][] measures) =>
        new(
            kind,
            board.Sequence,
            baseSequence,
            board.UnderlyingSymbol,
            board.ExpiryDate,
            board.ValuedAtUnixMilliseconds,
            board.SpotPrice,
            board.SpotQuotedAtUnixMilliseconds,
            board.PricingParametersVersion,
            board.ModelVolatility,
            board.Forward,
            board.IsSpotStale,
            board.IsExpired,
            composition,
            measureNames,
            changedOptionIndices,
            measures,
            measureNames is null ? null : TraderBoardMeasures.VenueNames);
}
