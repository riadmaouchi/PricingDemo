namespace MarketHistory.Entities;

public enum ArchivedKind
{
    SpotTicks,
    OptionSamples,
    TradedVolume,
}

public readonly record struct MarketArchivePath(ArchivedKind Kind, string UnderlyingSymbol, DateOnly Day)
{
    public static MarketArchivePath Of(ArchivedKind kind, string underlyingSymbol, DateOnly day) =>
        new(kind, underlyingSymbol.Trim().ToUpperInvariant(), day);

    public DateTimeOffset StartsAt => new(Day, TimeOnly.MinValue, TimeSpan.Zero);

    public DateTimeOffset EndsBefore => StartsAt.AddDays(1);

    public string RelativePath => $"kind={KindName}/underlying={UnderlyingSymbol}/day={Day:yyyy-MM-dd}/part.parquet";

    private string KindName => Kind switch
    {
        ArchivedKind.SpotTicks => "spot-ticks",
        ArchivedKind.OptionSamples => "option-samples",
        ArchivedKind.TradedVolume => "traded-volume",
        _ => throw new InvalidOperationException($"The archive has no name for {Kind}."),
    };
}
