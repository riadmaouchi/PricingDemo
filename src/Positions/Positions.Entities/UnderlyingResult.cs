namespace Positions.Entities;

public sealed record UnderlyingResult(string UnderlyingSymbol, decimal? Result, int OptionsMeasured, int OptionsNotMeasured)
{
    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    public static bool IsPeriod(DateTimeOffset from, DateTimeOffset to) => to > from && to - from <= LongestPeriod;

    public static IReadOnlyList<UnderlyingResult> Of(IEnumerable<(string UnderlyingSymbol, decimal? Result)> options) =>
    [
        .. options
            .GroupBy(option => option.UnderlyingSymbol, option => option.Result, StringComparer.Ordinal)
            .OrderBy(underlying => underlying.Key, StringComparer.Ordinal)
            .Select(underlying => new UnderlyingResult(
                underlying.Key,
                underlying.Any(result => result is not null) ? underlying.Sum() : null,
                underlying.Count(result => result is not null),
                underlying.Count(result => result is null))),
    ];
}
