namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.DeskVolatilityMarksRevision")]
public sealed record DeskVolatilityMarksRevision(
    [property: Id(0)] long Version,
    [property: Id(1)] double AtTheMoneyShift,
    [property: Id(2)] double SkewShift,
    [property: Id(3)] string ChangedBy,
    [property: Id(4)] DateTimeOffset ChangedAt,
    [property: Id(5)] string? Reason = null);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.DeskVolatilityMarksView")]
public sealed record DeskVolatilityMarksView(
    [property: Id(0)] DateOnly ExpiryDate,
    [property: Id(1)] double AtTheMoneyShift,
    [property: Id(2)] double SkewShift,
    [property: Id(3)] long Version,
    [property: Id(4)] DeskVolatilityMarksRevision[] Revisions);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.DeskVolatilityMarksChange")]
public sealed record DeskVolatilityMarksChange(
    [property: Id(0)] bool IsAccepted,
    [property: Id(1)] string? Rejection,
    [property: Id(2)] DeskVolatilityMarksView View);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.HeldDeskMarks")]
public sealed record HeldDeskMarks(
    [property: Id(0)] DateOnly ExpiryDate,
    [property: Id(1)] double AtTheMoneyShift,
    [property: Id(2)] double SkewShift,
    [property: Id(3)] long Version,
    [property: Id(4)] string ChangedBy,
    [property: Id(5)] DateTimeOffset BackToTheMarketAt);

[Alias("Pricing.IDeskVolatilityMarksGrain")]
public interface IDeskVolatilityMarksGrain : IGrainWithStringKey
{
    const string VersionConflict = "VersionConflict";
    const string OutOfRange = "OutOfRange";
    const string ExpiredBy = "desk-marks-lifetime";

    [Orleans.Concurrency.AlwaysInterleave]
    [Alias("Describe")]
    Task<DeskVolatilityMarksView> DescribeAsync(DateOnly expiryDate);

    [Orleans.Concurrency.AlwaysInterleave]
    [Alias("DescribeHeld")]
    Task<HeldDeskMarks[]> DescribeHeldAsync();

    [Alias("Change")]
    Task<DeskVolatilityMarksChange> ChangeAsync(DateOnly expiryDate, double atTheMoneyShift, double skewShift, long expectedVersion, string changedBy, string? reason = null);
}
