using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Adapters;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

[GenerateSerializer]
[Alias("Quoting.HedgeOrderSample")]
public sealed record HedgeOrderSample([property: Id(0)] DateTimeOffset At, [property: Id(1)] decimal Price);

[GenerateSerializer]
[Alias("Quoting.HedgeOrderRecord")]
public sealed class HedgeOrderRecord
{
    [Id(0)]
    public HedgeOrderTerms? Terms { get; set; }

    [Id(1)]
    public string State { get; set; } = nameof(HedgeOrderState.Working);

    [Id(2)]
    public decimal Filled { get; set; }

    [Id(3)]
    public decimal FilledNotional { get; set; }

    [Id(4)]
    public decimal? ArrivalPrice { get; set; }

    [Id(5)]
    public List<HedgeOrderSample> Samples { get; set; } = [];

    [Id(6)]
    public List<DeskHedgeLine> Slices { get; set; } = [];

    [Id(7)]
    public Guid? PendingSliceId { get; set; }

    [Id(8)]
    public decimal PendingSliceUnits { get; set; }

    [Id(9)]
    public string? Refusal { get; set; }

    [Id(10)]
    public DateTimeOffset? VolumeCountedUpTo { get; set; }

    [Id(11)]
    public decimal? ShownSize { get; set; }

    [Id(12)]
    public List<decimal>? VolumeWeights { get; set; }

    [Id(13)]
    public List<HedgeVenueShare>? PendingShares { get; set; }
}

public sealed partial class HedgeOrderGrain(
    [PersistentState("hedge-order", QuotingStorage.Name)] IPersistentState<HedgeOrderRecord> record,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptions<QuotingGrainOptions> options,
    RecordedMarketBenchmarks recordedMarket,
    IHedgeVenue hedgeVenue,
    ILogger<HedgeOrderGrain> logger) : Grain, IHedgeOrderGrain, IRemindable
{
    public const string SlicesReminder = "hedge-order-slices";

    private static readonly TimeSpan ReminderPeriod = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan TradedVolumeLookBack = HedgeOrder.TradedVolumeLookBack;

    public static readonly TimeSpan TradedVolumeSettling = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan VolumeProfileReadingTimeout = TimeSpan.FromSeconds(3);

    private HedgeOrder? order;
    private IGrainTimer? slicing;
    private decimal? recordedTimeWeightedPrice;

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        if (record.State.Terms is { } terms && record.State.Refusal is null && ScheduleOf(terms) is { } schedule)
        {
            order = HedgeOrder.Restored(
                schedule with { Profile = record.State.VolumeWeights is { } weights ? new VolumeProfile(weights) : null },
                record.State.ArrivalPrice,
                Enum.Parse<HedgeOrderState>(record.State.State),
                record.State.Filled,
                record.State.FilledNotional,
                record.State.Samples.Select(sample => new MarketSample(sample.At, sample.Price, 0m)));
            if (HasWorkLeft)
            {
                StartSlicing();
            }
        }

        return Task.CompletedTask;
    }

    public async Task<HedgeOrderView> StartAsync(HedgeOrderTerms terms)
    {
        if (record.State.Terms is not null)
        {
            return View();
        }

        var schedule = ScheduleOf(terms) ?? throw new ArgumentException($"Side {terms.Side} or strategy {terms.Strategy} is unknown.", nameof(terms));
        record.State.Terms = terms;
        var now = timeProvider.GetUtcNow();
        var arrivalPrice = await MarketPriceAsync(terms.UnderlyingSymbol);
        if (HedgeOrder.RefusalOf(schedule, now, await IsVolumeTradedAsync(schedule, terms.UnderlyingSymbol, now), arrivalPrice) is { } refusal)
        {
            record.State.Refusal = refusal.ToString();
            await record.WriteStateAsync();
            return View();
        }

        var profile = await VolumeProfileOfAsync(terms, schedule);
        record.State.VolumeWeights = profile is null ? null : [.. profile.Weights];
        order = new HedgeOrder(schedule with { Profile = profile }, arrivalPrice);
        await PersistAsync();
        await this.RegisterOrUpdateReminder(SlicesReminder, ReminderPeriod, ReminderPeriod, CancellationToken.None);
        await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).FollowHedgeOrderAsync(this.GetPrimaryKey());
        StartSlicing();
        LogStarted(this.GetPrimaryKey(), terms.Strategy, terms.Side, terms.Units, terms.UnderlyingSymbol, terms.DecidedBy);
        return View();
    }

    private async Task<VolumeProfile?> VolumeProfileOfAsync(HedgeOrderTerms terms, SlicingSchedule schedule)
    {
        if (schedule.Strategy != SlicingStrategy.Vwap)
        {
            return null;
        }

        using var timeout = new CancellationTokenSource(VolumeProfileReadingTimeout, timeProvider);
        return await recordedMarket.VolumeProfileAsync(terms.UnderlyingSymbol.Trim().ToUpperInvariant(), terms.StartsAt, terms.EndsAt, timeout.Token);
    }

    public Task<HedgeOrderView> PauseAsync(string decidedBy) => ChangeAsync(current => current.Pause(), decidedBy);

    public Task<HedgeOrderView> ResumeAsync(string decidedBy) => ChangeAsync(ResumeWithoutTheVolumeOfThePause, decidedBy);

    public Task<HedgeOrderView> CancelAsync(string decidedBy) => ChangeAsync(current => current.Cancel(), decidedBy);

    public Task<HedgeOrderView> DescribeAsync() => Task.FromResult(View());

    public async Task ReceiveReminder(string reminderName, TickStatus status)
    {
        if (!HasWorkLeft)
        {
            await StopRemindingAsync();
        }
    }

    private bool ResumeWithoutTheVolumeOfThePause(HedgeOrder current)
    {
        if (!current.Resume())
        {
            return false;
        }

        record.State.VolumeCountedUpTo = timeProvider.GetUtcNow();
        return true;
    }

    private async Task<HedgeOrderView> ChangeAsync(Func<HedgeOrder, bool> change, string decidedBy)
    {
        if (order is null || !change(order))
        {
            return View();
        }

        await PersistAsync();
        if (!HasWorkLeft)
        {
            await StopRemindingAsync();
        }

        LogChanged(this.GetPrimaryKey(), order.State.ToString(), decidedBy);
        return View();
    }

    private bool HasWorkLeft => order is not null && (!order.IsOver || record.State.PendingSliceId is not null);

    private void StartSlicing()
    {
        var interval = options.Value.HedgeSliceInterval;
        slicing ??= this.RegisterGrainTimer(SliceAsync, new GrainTimerCreationOptions(TimeSpan.Zero, interval) { KeepAlive = true });
    }

    private async Task SliceAsync(CancellationToken cancellationToken)
    {
        if (order is null || record.State.Terms is not { } terms)
        {
            return;
        }

        if (record.State.PendingSliceId is { } pending)
        {
            await ExecuteSliceAsync(terms, pending, record.State.PendingSliceUnits, record.State.VolumeCountedUpTo);
            return;
        }

        var wasOver = order.IsOver;
        var now = timeProvider.GetUtcNow();
        var (volume, countedUpTo) = await VolumeSinceLastSliceAsync(terms, order.Schedule);
        var units = order.SliceAt(now, await MarketPriceAsync(terms.UnderlyingSymbol), volume);
        recordedTimeWeightedPrice = await recordedMarket.TimeWeightedPriceAsync(terms.UnderlyingSymbol, terms.StartsAt, order.BenchmarkPeriodEndAt(now));
        if (order.IsOver && !wasOver)
        {
            await PersistAsync();
            await StopRemindingAsync();
            return;
        }

        if (order is { State: HedgeOrderState.Working, Schedule.Strategy: SlicingStrategy.Resting })
        {
            (units, countedUpTo) = await RestAsync(terms, order, now);
        }

        if (units <= 0m)
        {
            return;
        }

        var sliceId = Guid.CreateVersion7();
        var countedBefore = record.State.VolumeCountedUpTo;
        record.State.VolumeCountedUpTo = countedUpTo ?? record.State.VolumeCountedUpTo;
        record.State.PendingSliceId = sliceId;
        record.State.PendingSliceUnits = units;
        await PersistAsync();
        await ExecuteSliceAsync(terms, sliceId, units, countedBefore);
    }

    private async Task ExecuteSliceAsync(HedgeOrderTerms terms, Guid sliceId, decimal units, DateTimeOffset? volumeCountedBefore)
    {
        var desk = GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var outcome = order is { Schedule: { Strategy: SlicingStrategy.Resting, LimitPrice: { } limit } }
            ? await desk.BookRestingFillAsync(sliceId, terms.UnderlyingSymbol, terms.Side, units, limit, terms.DecidedBy, record.State.PendingShares)
            : await desk.HedgeSliceAsync(sliceId, terms.UnderlyingSymbol, terms.Side, units, terms.DecidedBy, terms.LimitPrice);
        if (outcome.Refusal == nameof(HedgeRefusal.AwaitingVenue))
        {
            return;
        }

        if (outcome.Hedge is not { } fill || order is null)
        {
            record.State.PendingSliceId = null;
            record.State.PendingSliceUnits = 0m;
            record.State.PendingShares = null;
            record.State.VolumeCountedUpTo = volumeCountedBefore;
            await PersistAsync();
            if (!HasWorkLeft)
            {
                await StopRemindingAsync();
            }

            return;
        }

        order.RecordFill(fill.Units, fill.Price);
        record.State.Slices.Add(fill);
        record.State.PendingSliceId = null;
        record.State.PendingSliceUnits = 0m;
        record.State.PendingShares = null;
        await PersistAsync();
        if (order.IsOver)
        {
            await StopRemindingAsync();
        }
    }

    private async Task<(decimal Units, DateTimeOffset? CountedUpTo)> RestAsync(HedgeOrderTerms terms, HedgeOrder resting, DateTimeOffset now)
    {
        var from = record.State.VolumeCountedUpTo ?? terms.StartsAt;
        var settled = now - TradedVolumeSettling;
        var before = settled < terms.EndsAt ? settled : terms.EndsAt;
        if (before <= from || resting.Schedule.LimitPrice is not { } limit)
        {
            return (0m, null);
        }

        var slice = RestingSlice.Restored(resting.Schedule.Side, resting.Schedule.Units, limit, resting.Schedule.ShownSize, resting.Filled, record.State.ShownSize);
        var fills = await hedgeVenue.FillRestingAsync(terms.UnderlyingSymbol, slice, from, before);
        record.State.ShownSize = fills.Shown;
        record.State.PendingShares = [.. fills.Shares.Select(QuoteStreamMapping.ToLine)];
        record.State.VolumeCountedUpTo = before;
        return (fills.Units, before);
    }

    private async Task<bool> IsVolumeTradedAsync(SlicingSchedule schedule, string underlyingSymbol, DateTimeOffset now) =>
        schedule.Strategy is SlicingStrategy.Pov or SlicingStrategy.Resting
        && (await UnderlyingOf(underlyingSymbol).DescribeTradedVolumeAsync(now - TradedVolumeLookBack)).Length > 0;

    private async Task<(decimal Volume, DateTimeOffset? CountedUpTo)> VolumeSinceLastSliceAsync(HedgeOrderTerms terms, SlicingSchedule schedule)
    {
        if (schedule.Strategy != SlicingStrategy.Pov)
        {
            return (0m, null);
        }

        var from = record.State.VolumeCountedUpTo ?? terms.StartsAt;
        var seconds = (await UnderlyingOf(terms.UnderlyingSymbol).DescribeTradedVolumeAsync(from)).Where(second => second.StartsAt < terms.EndsAt).ToArray();
        return seconds.Length == 0
            ? (0m, null)
            : ((decimal)seconds.Sum(second => second.Volume), seconds.Max(second => second.StartsAt).AddSeconds(1));
    }

    private IUnderlyingGrain UnderlyingOf(string underlyingSymbol) => GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant());

    private async Task<decimal?> MarketPriceAsync(string underlyingSymbol) =>
        await GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant()).DescribeCompositeSpotAsync() is { Price: var price } && double.IsFinite(price) && price > 0
            ? decimal.Round((decimal)price, 8)
            : null;

    private async Task PersistAsync()
    {
        if (order is not null)
        {
            record.State.State = order.State.ToString();
            record.State.Filled = order.Filled;
            record.State.FilledNotional = order.FilledNotional;
            record.State.ArrivalPrice = order.ArrivalPrice;
            record.State.Samples = [.. order.Samples.Select(sample => new HedgeOrderSample(sample.At, sample.Price))];
        }

        await record.WriteStateAsync();
    }

    private async Task StopRemindingAsync()
    {
        slicing?.Dispose();
        slicing = null;
        if (await this.GetReminder(SlicesReminder, CancellationToken.None) is { } reminder)
        {
            await this.UnregisterReminder(reminder, CancellationToken.None);
        }
    }

    private HedgeOrderView View() => new(
        this.GetPrimaryKey(),
        record.State.Terms,
        record.State.Refusal is null ? order?.State.ToString() ?? record.State.State : "Refused",
        order?.Filled ?? 0m,
        order?.AveragePrice,
        order?.ArrivalPrice,
        recordedTimeWeightedPrice ?? order?.TimeWeightedPrice,
        record.State.Slices,
        record.State.Refusal,
        recordedTimeWeightedPrice is null ? nameof(HedgeBenchmarkSource.OwnSamples) : nameof(HedgeBenchmarkSource.RecordedMarket),
        [.. (order?.AllowedActions ?? []).Select(action => action.ToString())],
        order?.Schedule.Profile is not null);

    private static SlicingSchedule? ScheduleOf(HedgeOrderTerms terms) =>
        Enum.TryParse<HedgeSide>(terms.Side, ignoreCase: false, out var side) && Enum.IsDefined(side)
        && Enum.TryParse<SlicingStrategy>(terms.Strategy, ignoreCase: false, out var strategy) && Enum.IsDefined(strategy)
            ? new SlicingSchedule(strategy, side, terms.Units, terms.StartsAt, terms.EndsAt, terms.LimitPrice, terms.ParticipationRate, null, terms.ShownSize)
            : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "Hedge order {OrderId} started: {Strategy} {Side} {Units} {Underlying}, decided by {DecidedBy}")]
    private partial void LogStarted(Guid orderId, string strategy, string side, decimal units, string underlying, string decidedBy);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hedge order {OrderId} is {State}, decided by {DecidedBy}")]
    private partial void LogChanged(Guid orderId, string state, string decidedBy);
}
