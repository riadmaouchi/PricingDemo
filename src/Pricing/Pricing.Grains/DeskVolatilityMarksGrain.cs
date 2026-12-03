using Pricing.Contracts;
using Pricing.Entities;

namespace Pricing.Grains;

public static class DeskStorage
{
    public const string Name = "desk";
}

[GenerateSerializer]
[Alias("Pricing.DeskVolatilityMarksRecord")]
public sealed class DeskVolatilityMarksRecord
{
    [Id(0)]
    public Dictionary<DateOnly, List<DeskVolatilityMarksRevision>> RevisionsByExpiry { get; set; } = [];
}

public sealed class DeskVolatilityMarksGrain(
    [PersistentState("volatility-marks", DeskStorage.Name)] IPersistentState<DeskVolatilityMarksRecord> record,
    TimeProvider timeProvider) : Grain, IDeskVolatilityMarksGrain
{
    public const int KeptRevisions = 20;

    public Task<DeskVolatilityMarksView> DescribeAsync(DateOnly expiryDate) => Task.FromResult(ViewOf(expiryDate));

    public async Task<DeskVolatilityMarksChange> ChangeAsync(DateOnly expiryDate, double atTheMoneyShift, double skewShift, long expectedVersion, string changedBy)
    {
        var marks = new DeskVolatilityMarks(atTheMoneyShift, skewShift);
        var current = ViewOf(expiryDate);
        if (!marks.IsValid)
        {
            return new DeskVolatilityMarksChange(false, IDeskVolatilityMarksGrain.OutOfRange, current);
        }

        if (expectedVersion != current.Version)
        {
            return new DeskVolatilityMarksChange(false, IDeskVolatilityMarksGrain.VersionConflict, current);
        }

        var revision = new DeskVolatilityMarksRevision(current.Version + 1, atTheMoneyShift, skewShift, changedBy, timeProvider.GetUtcNow());
        var revisions = record.State.RevisionsByExpiry.TryGetValue(expiryDate, out var kept) ? kept : [];
        revisions.Insert(0, revision);
        if (revisions.Count > KeptRevisions)
        {
            revisions.RemoveRange(KeptRevisions, revisions.Count - KeptRevisions);
        }

        record.State.RevisionsByExpiry[expiryDate] = revisions;
        await record.WriteStateAsync();
        await GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(this.GetPrimaryKeyString(), expiryDate))
            .ApplyDeskVolatilityMarksAsync(atTheMoneyShift, skewShift, revision.Version);
        return new DeskVolatilityMarksChange(true, null, ViewOf(expiryDate));
    }

    private DeskVolatilityMarksView ViewOf(DateOnly expiryDate) =>
        record.State.RevisionsByExpiry.TryGetValue(expiryDate, out var revisions) && revisions is [var latest, ..]
            ? new DeskVolatilityMarksView(expiryDate, latest.AtTheMoneyShift, latest.SkewShift, latest.Version, [.. revisions])
            : new DeskVolatilityMarksView(expiryDate, 0, 0, 0, []);
}
