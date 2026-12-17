using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public interface IDeskVolatilityMarks
{
    Task<DeskVolatilityMarksView> DescribeAsync(string underlyingSymbol, DateOnly expiryDate);

    Task<DeskVolatilityMarksChange> ChangeAsync(string underlyingSymbol, DateOnly expiryDate, double atTheMoneyShift, double skewShift, long expectedVersion, string changedBy, string? reason);
}

public sealed class OrleansDeskVolatilityMarks(IClusterClient clusterClient) : IDeskVolatilityMarks
{
    private IDeskVolatilityMarksGrain MarksOf(string underlyingSymbol) =>
        clusterClient.GetGrain<IDeskVolatilityMarksGrain>(underlyingSymbol.Trim().ToUpperInvariant());

    public Task<DeskVolatilityMarksView> DescribeAsync(string underlyingSymbol, DateOnly expiryDate) =>
        MarksOf(underlyingSymbol).DescribeAsync(expiryDate);

    public Task<DeskVolatilityMarksChange> ChangeAsync(string underlyingSymbol, DateOnly expiryDate, double atTheMoneyShift, double skewShift, long expectedVersion, string changedBy, string? reason) =>
        MarksOf(underlyingSymbol).ChangeAsync(expiryDate, atTheMoneyShift, skewShift, expectedVersion, changedBy, reason);
}

public sealed record DeskVolatilityMarksRevisionMessage(long Version, double AtTheMoneyShift, double SkewShift, string ChangedBy, long ChangedAtUnixMilliseconds, string? Reason);

public sealed record DeskVolatilityMarksMessage(string ExpiryDate, double AtTheMoneyShift, double SkewShift, long Version, DeskVolatilityMarksRevisionMessage[] Revisions)
{
    public static DeskVolatilityMarksMessage Of(DeskVolatilityMarksView view) =>
        new(
            view.ExpiryDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            view.AtTheMoneyShift,
            view.SkewShift,
            view.Version,
            [.. view.Revisions.Select(revision => new DeskVolatilityMarksRevisionMessage(revision.Version, revision.AtTheMoneyShift, revision.SkewShift, revision.ChangedBy, revision.ChangedAt.ToUnixTimeMilliseconds(), revision.Reason))]);
}

public sealed record DeskVolatilityMarksChangeMessage(bool IsAccepted, string? Rejection, DeskVolatilityMarksMessage Marks)
{
    public static DeskVolatilityMarksChangeMessage Of(DeskVolatilityMarksChange change) =>
        new(change.IsAccepted, change.Rejection, DeskVolatilityMarksMessage.Of(change.View));
}

public sealed class ClientBoardView(bool showsVenueQuotes)
{
    private readonly int[] hiddenMeasures = showsVenueQuotes ? TraderBoardMeasures.DeskOnly : [.. TraderBoardMeasures.DeskOnly, .. TraderBoardMeasures.VenueQuotes];
    private double[] unknownValues = [];

    public OptionChainBoard ForClients(OptionChainBoard board)
    {
        var optionCount = board.Composition.OptionCount;
        if (unknownValues.Length != optionCount)
        {
            unknownValues = new double[optionCount];
            unknownValues.AsSpan().Fill(double.NaN);
        }

        var measures = (double[][])board.Measures.Clone();
        foreach (var measure in hiddenMeasures)
        {
            measures[measure] = unknownValues;
        }

        return board with { Measures = measures };
    }
}
