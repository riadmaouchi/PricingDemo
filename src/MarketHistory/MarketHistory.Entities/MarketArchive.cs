namespace MarketHistory.Entities;

public enum ArchivedKind
{
    SpotTicks,
    OptionSamples,
}

public readonly record struct MarketArchivePath(ArchivedKind Kind, string UnderlyingSymbol, DateOnly Day)
{
    public static MarketArchivePath Of(ArchivedKind kind, string underlyingSymbol, DateOnly day) =>
        new(kind, underlyingSymbol.Trim().ToUpperInvariant(), day);

    public DateTimeOffset StartsAt => new(Day, TimeOnly.MinValue, TimeSpan.Zero);

    public DateTimeOffset EndsBefore => StartsAt.AddDays(1);

    public string RelativePath => $"kind={KindName}/underlying={UnderlyingSymbol}/day={Day:yyyy-MM-dd}/part.parquet";

    private string KindName => Kind == ArchivedKind.SpotTicks ? "spot-ticks" : "option-samples";
}
