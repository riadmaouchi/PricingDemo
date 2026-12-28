using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Pricing.Entities;
using RequestHistory.Contracts;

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

    [Id(1)]
    public List<UntoldDeskMarks>? Untold { get; set; }

    public bool ForgetExpiriesBefore(DateOnly today)
    {
        var expired = RevisionsByExpiry.Keys.Where(expiryDate => expiryDate < today).ToArray();
        foreach (var expiryDate in expired)
        {
            RevisionsByExpiry.Remove(expiryDate);
        }

        return expired.Length > 0;
    }
}

public sealed partial class DeskVolatilityMarksGrain(
    [PersistentState("volatility-marks", DeskStorage.Name)] IPersistentState<DeskVolatilityMarksRecord> record,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptions<PricingGrainOptions> options,
    PricingEngineMetrics metrics,
    IMessagePublisher publisher,
    ILogger<DeskVolatilityMarksGrain> logger) : Grain, IDeskVolatilityMarksGrain
{
    public const int KeptRevisions = 20;
    public const string ExpiryReason = "The marks reached the end of their lifetime";

    private static readonly TimeSpan TellingTimeout = TimeSpan.FromSeconds(5);

    private IGrainTimer? expiryTimer;
    private IGrainTimer? tellingTimer;

    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        if (record.State.ForgetExpiriesBefore(Today))
        {
            await record.WriteStateAsync(cancellationToken);
        }

        await ExpireOutlivedMarksAsync(cancellationToken);
        TellTheDecisionLog();
    }

    private DateOnly Today => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    public Task<DeskVolatilityMarksView> DescribeAsync(DateOnly expiryDate) => Task.FromResult(ViewOf(expiryDate));

    public Task<HeldDeskMarks[]> DescribeHeldAsync() => Task.FromResult(HeldMarks().OrderBy(held => held.ExpiryDate).ToArray());

    private IEnumerable<HeldDeskMarks> HeldMarks() =>
        from marked in record.State.RevisionsByExpiry
        where marked.Value.Count > 0
        let latest = marked.Value[0]
        where !new DeskVolatilityMarks(latest.AtTheMoneyShift, latest.SkewShift).IsNeutral
        select new HeldDeskMarks(marked.Key, latest.AtTheMoneyShift, latest.SkewShift, latest.Version, latest.ChangedBy, latest.ChangedAt + options.Value.MarksLifetime);

    public async Task<DeskVolatilityMarksChange> ChangeAsync(DateOnly expiryDate, double atTheMoneyShift, double skewShift, long expectedVersion, string changedBy, string? reason = null)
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

        var held = new DeskVolatilityMarks(current.AtTheMoneyShift, current.SkewShift);
        if (options.Value.MarksPolicy.RefusalOf(held, marks, reason) is { } refusal)
        {
            return new DeskVolatilityMarksChange(false, refusal.ToString(), current);
        }

        var kind = options.Value.MarksPolicy.IsLarge(held, marks) ? "large" : "small";
        await RecordAsync(expiryDate, marks, changedBy, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim());
        metrics.RecordDeskMarksChange(this.GetPrimaryKeyString(), kind);
        if (kind == "large")
        {
            LogLargeChange(this.GetPrimaryKeyString(), expiryDate, changedBy, DeskMarksPolicy.ChangeInPoints(held, marks), reason?.Trim() ?? string.Empty);
        }

        ScheduleTheNextExpiry();
        return new DeskVolatilityMarksChange(true, null, ViewOf(expiryDate));
    }

    private async Task RecordAsync(DateOnly expiryDate, DeskVolatilityMarks marks, string changedBy, string? reason)
    {
        var current = ViewOf(expiryDate);
        var revision = new DeskVolatilityMarksRevision(current.Version + 1, marks.AtTheMoneyShift, marks.SkewShift, changedBy, timeProvider.GetUtcNow(), reason);
        var revisions = record.State.RevisionsByExpiry.TryGetValue(expiryDate, out var kept) ? kept : [];
        revisions.Insert(0, revision);
        if (revisions.Count > KeptRevisions)
        {
            revisions.RemoveRange(KeptRevisions, revisions.Count - KeptRevisions);
        }

        record.State.RevisionsByExpiry[expiryDate] = revisions;
        record.State.ForgetExpiriesBefore(Today);
        (record.State.Untold ??= []).Add(new UntoldDeskMarks(Guid.CreateVersion7(), expiryDate, current.AtTheMoneyShift, current.SkewShift, revision));
        await record.WriteStateAsync();
        TellTheDecisionLog();
        await GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(this.GetPrimaryKeyString(), expiryDate))
            .ApplyDeskVolatilityMarksAsync(marks.AtTheMoneyShift, marks.SkewShift, revision.Version);
    }

    private void TellTheDecisionLog()
    {
        if (record.State.Untold is not { Count: > 0 })
        {
            return;
        }

        tellingTimer ??= this.RegisterGrainTimer(TellUntoldDecisionsAsync, new GrainTimerCreationOptions(TimeSpan.Zero, options.Value.DecisionLogRetry) { KeepAlive = true });
    }

    private async Task TellUntoldDecisionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (record.State.Untold is [var untold, ..])
            {
                using var telling = new CancellationTokenSource(TellingTimeout, timeProvider);
                await publisher.PublishIdempotentlyAsync(DeskDecisionTopics.DecisionsTaken, this.GetPrimaryKeyString(), untold.DecisionId.ToString(), untold.ToDecision(this.GetPrimaryKeyString()), telling.Token);
                record.State.Untold.Remove(untold);
                await record.WriteStateAsync(cancellationToken);
            }

            tellingTimer?.Dispose();
            tellingTimer = null;
        }
        catch (Exception exception)
        {
            LogTellingDeferred(exception, this.GetPrimaryKeyString());
        }
    }

    private async Task ExpireOutlivedMarksAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var (expiryDate, revisions) in record.State.RevisionsByExpiry.ToArray())
        {
            if (revisions is [var latest, ..] && options.Value.MarksPolicy.HasExpired(new DeskVolatilityMarks(latest.AtTheMoneyShift, latest.SkewShift), latest.ChangedAt, now))
            {
                await RecordAsync(expiryDate, DeskVolatilityMarks.Neutral, IDeskVolatilityMarksGrain.ExpiredBy, ExpiryReason);
                metrics.RecordDeskMarksChange(this.GetPrimaryKeyString(), "expired");
                LogExpired(this.GetPrimaryKeyString(), expiryDate, latest.ChangedBy);
            }
        }

        ScheduleTheNextExpiry();
    }

    private void ScheduleTheNextExpiry()
    {
        expiryTimer?.Dispose();
        expiryTimer = null;
        var nextExpiry = HeldMarks()
            .Select(held => held.BackToTheMarketAt)
            .DefaultIfEmpty(DateTimeOffset.MaxValue)
            .Min();
        if (nextExpiry == DateTimeOffset.MaxValue)
        {
            return;
        }

        var dueIn = nextExpiry - timeProvider.GetUtcNow();
        expiryTimer = this.RegisterGrainTimer(ExpireOutlivedMarksAsync, dueIn > TimeSpan.Zero ? dueIn : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    private DeskVolatilityMarksView ViewOf(DateOnly expiryDate) =>
        record.State.RevisionsByExpiry.TryGetValue(expiryDate, out var revisions) && revisions is [var latest, ..]
            ? new DeskVolatilityMarksView(expiryDate, latest.AtTheMoneyShift, latest.SkewShift, latest.Version, [.. revisions])
            : new DeskVolatilityMarksView(expiryDate, 0, 0, 0, []);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Desk volatility marks of {UnderlyingSymbol} {ExpiryDate} moved by {Points} points by {ChangedBy}: {Reason}")]
    private partial void LogLargeChange(string underlyingSymbol, DateOnly expiryDate, string changedBy, double points, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Changes of the desk marks of {UnderlyingSymbol} wait to be told to the decision log")]
    private partial void LogTellingDeferred(Exception exception, string underlyingSymbol);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Desk volatility marks of {UnderlyingSymbol} {ExpiryDate} set by {ChangedBy} expired and went back to the market")]
    private partial void LogExpired(string underlyingSymbol, DateOnly expiryDate, string changedBy);
}
