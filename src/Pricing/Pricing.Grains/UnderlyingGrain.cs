using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Grains;

[GenerateSerializer]
[Alias("Pricing.SpotHistoryRecord")]
public sealed class SpotHistoryRecord
{
    [Id(0)]
    public List<DateTimeOffset> SampledAt { get; set; } = [];

    [Id(1)]
    public List<double> Prices { get; set; } = [];
}

public sealed partial class UnderlyingGrain(
    [PersistentState("spot-history", DeskStorage.Name)] IPersistentState<SpotHistoryRecord> spotHistoryRecord,
    IOptions<PricingGrainOptions> options,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptionExpirySchedule expirySchedule,
    PricingEngineMetrics metrics,
    ILogger<UnderlyingGrain> logger) : Grain, IUnderlyingGrain
{
    private SpotHistory spotHistory = new([]);
    private readonly HashSet<DateOnly> followedExpiries = [];
    private readonly CompositeSpot compositeSpot = new(options.Value.VenueQuoteStalenessThreshold);
    private SpotQuote? latestSpot;
    private readonly RecentTradedVolume tradedVolume = new(options.Value.TradedVolumeKept);
    private UnderlyingPricingParametersUpdate? latestPricingParameters;
    private readonly Dictionary<(DateOnly ExpiryDate, string Venue), VenueChainQuotes> latestMarketQuotes = [];
    private readonly VolatilitySurfaceComparison surfaceComparison = new(options.Value.VolatilitySurfaceSmileLifetime, timeProvider);
    private DateTimeOffset lastSurfaceLoggedAt;
    private (DateTimeOffset ComparedAt, SurfaceAgainstSmiles Comparison)? latestComparison;

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        spotHistory = new SpotHistory(spotHistoryRecord.State.SampledAt.Zip(spotHistoryRecord.State.Prices, (sampledAt, price) => new SpotSample(sampledAt, price)));
        this.RegisterGrainTimer(SampleTheSpotAsync, TimeSpan.Zero, options.Value.SpotHistorySamplingInterval);
        var conflationInterval = options.Value.SpotConflationInterval;
        this.RegisterGrainTimer(PublishConflatedSpotToFollowedChainsAsync, conflationInterval, conflationInterval);
        var comparisonInterval = options.Value.VolatilitySurfaceComparisonInterval;
        this.RegisterGrainTimer(CompareTheSurfaceWithTheSmiles, comparisonInterval, comparisonInterval);
        if (!string.Equals(this.GetPrimaryKeyString(), options.Value.StablecoinBasisUnderlying, StringComparison.OrdinalIgnoreCase))
        {
            var basisInterval = options.Value.StablecoinBasisRefreshInterval;
            this.RegisterGrainTimer(ReadTheStablecoinBasisAsync, TimeSpan.Zero, basisInterval);
        }

        return Task.CompletedTask;
    }

    public Task<CompositeSpotReading?> DescribeCompositeSpotAsync() =>
        DescribeCompositeSpotWithinAsync(options.Value.VenueQuoteStalenessThreshold);

    public Task<CompositeSpotReading?> DescribeCompositeSpotWithinAsync(TimeSpan oldestVenueQuote) =>
        Task.FromResult(compositeSpot.IndexAt(timeProvider.GetUtcNow(), oldestVenueQuote) is { } spot ? new CompositeSpotReading(spot.Price, spot.QuotedAt) : null);

    public Task<SpotHistoryReading> DescribeSpotHistoryAsync()
    {
        var now = timeProvider.GetUtcNow();
        var samples = spotHistory.SamplesAt(now);
        return Task.FromResult(new SpotHistoryReading([.. samples.Select(sample => sample.SampledAt)], [.. samples.Select(sample => sample.Price)], spotHistory.PriceADayBefore(now), compositeSpot.IndexAt(now)?.Price));
    }

    private async Task SampleTheSpotAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (compositeSpot.IndexAt(now) is not { } spot || !spotHistory.Record(spot.Price, now))
        {
            return;
        }

        var samples = spotHistory.SamplesAt(now);
        spotHistoryRecord.State.SampledAt = [.. samples.Select(sample => sample.SampledAt)];
        spotHistoryRecord.State.Prices = [.. samples.Select(sample => sample.Price)];
        try
        {
            await spotHistoryRecord.WriteStateAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogSpotHistoryNotKept(exception, this.GetPrimaryKeyString());
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The spot history of {Underlying} could not be kept; it stays in memory until the next sample")]
    private partial void LogSpotHistoryNotKept(Exception exception, string underlying);

    private async Task ReadTheStablecoinBasisAsync()
    {
        try
        {
            if (await GrainFactory.GetGrain<IUnderlyingGrain>(options.Value.StablecoinBasisUnderlying).DescribeCompositeSpotAsync() is { } basis)
            {
                compositeSpot.ApplyBasis(new StablecoinBasis(basis.Price, basis.QuotedAt));
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStablecoinBasisUnavailable(exception, this.GetPrimaryKeyString());
        }
    }

    public Task ReportChainSmileAsync(DateOnly expiryDate, ChainSmileReport smile)
    {
        surfaceComparison.Record(new ExpirySmile(
            expiryDate,
            smile.ValuedAt,
            smile.Forward,
            new VolatilitySmile(smile.Level, smile.WingSlope, smile.Skew, smile.Shift, smile.Curvature, smile.Forward, smile.YearsToExpiry, smile.RootMeanSquareError),
            [.. smile.Strikes.Select((strike, index) => new SmileObservation(strike, smile.Volatilities[index], smile.Weights[index]))],
            smile.BidVolatilities is { } bids && smile.AskVolatilities is { } asks
                ? [.. bids.Select((bid, index) => new OptionImpliedVolatilities(bid, smile.Volatilities[index], asks[index]))]
                : null));
        return Task.CompletedTask;
    }

    private Task CompareTheSurfaceWithTheSmiles(CancellationToken cancellationToken)
    {
        var startedAt = timeProvider.GetTimestamp();
        var now = timeProvider.GetUtcNow();
        if (surfaceComparison.Compare(now) is not { } comparison)
        {
            return Task.CompletedTask;
        }

        latestComparison = (now, comparison);
        var underlying = this.GetPrimaryKeyString();
        metrics.RecordSurfaceComparison(
            underlying,
            timeProvider.GetElapsedTime(startedAt),
            comparison.SurfaceVolatilityError,
            comparison.SmilesVolatilityError,
            comparison.CalendarArbitragesBetweenSmiles,
            comparison.StaticArbitragesOfTheSurface);
        foreach (var candidate in comparison.Candidates)
        {
            metrics.RecordModelAgainstTheMarket(underlying, candidate.Model, candidate.OutsideTheSpread);
        }

        if (now - lastSurfaceLoggedAt >= TimeSpan.FromMinutes(1))
        {
            lastSurfaceLoggedAt = now;
            foreach (var candidate in comparison.Candidates)
            {
                LogCandidateSurface(
                    underlying,
                    candidate.Model,
                    candidate.OutsideTheSpread,
                    candidate.ShareWithinTheSpread,
                    candidate.VolatilityError,
                    candidate.StaticArbitrages,
                    candidate.Calibration.TotalMilliseconds,
                    string.Join(" ", candidate.ErrorByExpiry.Select(error => error.ToString("F3", System.Globalization.CultureInfo.InvariantCulture))));
            }

            LogSurfaceComparison(
                underlying,
                comparison.Expiries,
                comparison.SurfaceVolatilityError,
                comparison.SmilesVolatilityError,
                comparison.CalendarArbitragesBetweenSmiles,
                comparison.StaticArbitragesOfTheSurface,
                timeProvider.GetElapsedTime(startedAt).TotalMilliseconds,
                comparison.ExecutableCalendarArbitrages,
                string.Join(" ", comparison.ByExpiry.Select(expiry => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{expiry.YearsToExpiry * 365:F1}d={expiry.SurfaceVolatilityError:F3}/{expiry.SmileVolatilityError:F3}"))));
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Surface model {Model} for {Underlying}: outside the spread {OutsideTheSpread:F4}, within the spread {ShareWithinTheSpread:P1}, volatility error {VolatilityError:F4}, static arbitrages {StaticArbitrages}, calibrated in {CalibrationMilliseconds:F1} ms; by expiry {ByExpiry}")]
    private partial void LogCandidateSurface(string underlying, string model, double outsideTheSpread, double shareWithinTheSpread, double volatilityError, int staticArbitrages, double calibrationMilliseconds, string byExpiry);

    [LoggerMessage(Level = LogLevel.Information, Message = "Volatility surface of {Underlying} over {Expiries} expiries: volatility error {SurfaceError:F4} (smiles {SmilesError:F4}), calendar arbitrages {SurfaceArbitrages} (smiles {SmileArbitrages}), calibrated in {CalibrationMilliseconds:F1} ms, executable calendar arbitrages in the quotes {ExecutableCalendarArbitrages}; by expiry surface/smile {ByExpiry}")]
    private partial void LogSurfaceComparison(string underlying, int expiries, double surfaceError, double smilesError, int smileArbitrages, int surfaceArbitrages, double calibrationMilliseconds, int executableCalendarArbitrages, string byExpiry);

    public Task QuoteVenueSpotAsync(string venue, double price, DateTimeOffset quotedAt)
    {
        compositeSpot.Record(new VenueSpotQuote(venue, price, quotedAt), timeProvider.GetUtcNow());
        return Task.CompletedTask;
    }

    public Task RecordVenueTradedSecondAsync(TradedSecondReading second)
    {
        tradedVolume.Record(
            new VenueTradedVolume(second.Venue, second.StartsAt, second.Volume, second.Low, second.High, second.VolumeWeightedPrice, second.TradeCount),
            timeProvider.GetUtcNow());
        return Task.CompletedTask;
    }

    public Task<TradedSecondReading[]> DescribeTradedVolumeAsync(DateTimeOffset since)
    {
        var now = timeProvider.GetUtcNow();
        return Task.FromResult<TradedSecondReading[]>(
        [
            .. tradedVolume.Since(since, now)
                .Select(second => (Second: second, Dollars: compositeSpot.DollarsPerPriceOf(second.Venue, now)))
                .Where(entry => entry.Dollars is not null)
                .Select(entry => new TradedSecondReading(
                    entry.Second.Venue,
                    entry.Second.StartsAt,
                    entry.Second.Volume,
                    entry.Second.Low * entry.Dollars!.Value,
                    entry.Second.High * entry.Dollars.Value,
                    entry.Second.VolumeWeightedPrice * entry.Dollars.Value,
                    entry.Second.TradeCount)),
        ]);
    }

    public async Task ApplyPricingParametersAsync(UnderlyingPricingParametersUpdate pricingParameters)
    {
        if (latestPricingParameters is { } current && current.Version >= pricingParameters.Version)
        {
            return;
        }

        latestPricingParameters = pricingParameters;
        foreach (var expiryDate in followedExpiries)
        {
            await OptionChainGrainFor(expiryDate).ApplyPricingParametersAsync(pricingParameters);
        }
    }

    public async Task QuoteOptionChainMarketAsync(DateOnly expiryDate, OptionChainMarketQuotes marketQuotes)
    {
        var key = (expiryDate, marketQuotes.Venue);
        if (!latestMarketQuotes.TryGetValue(key, out var chainQuotes))
        {
            chainQuotes = new VenueChainQuotes();
            latestMarketQuotes[key] = chainQuotes;
        }

        var quotesMoved = chainQuotes.Merge(marketQuotes.ToVenueOptionTicks());
        var forwardMoved = chainQuotes.RecordForward(marketQuotes.Forward?.ToVenueForward());
        if (!quotesMoved && !forwardMoved)
        {
            return;
        }

        if (followedExpiries.Contains(expiryDate))
        {
            await OptionChainGrainFor(expiryDate).QuoteMarketAsync(chainQuotes.ToMarketQuotes(marketQuotes.Venue));
        }
    }

    public Task<VolatilitySurfaceReading?> DescribeVolatilitySurfaceAsync() =>
        Task.FromResult(latestComparison is var (comparedAt, comparison) ? VolatilitySurfaceReadings.Of(comparedAt, comparison) : null);

    public Task<SurfaceVolatilityPoint[]> VolatilitiesOnTheSurfaceAsync(DateOnly expiryDate, double[] strikesOverForward)
    {
        if (latestComparison is not var (comparedAt, comparison))
        {
            return Task.FromResult<SurfaceVolatilityPoint[]>([]);
        }

        return Task.FromResult(VolatilitySurfaceReadings.PointsOf(comparison.Surface, YearFraction.Actual365Fixed(comparedAt, ExpiresAt(expiryDate)), strikesOverForward));
    }

    public Task<ForwardCurvePoint[]> DescribeForwardCurveAsync()
    {
        var curve = ForwardCurveAt(timeProvider.GetUtcNow());
        return Task.FromResult<ForwardCurvePoint[]>([.. curve.Select(point => new ForwardCurvePoint(point.ExpiryDate, point.YearsToExpiry, point.Carry, point.Forward, point.Venues, point.FuturesPrices))]);
    }

    public Task<UnlistedOptionReading> ValueUnlistedOptionAsync(DateOnly expiryDate, double strike, OptionRightCode right)
    {
        var now = timeProvider.GetUtcNow();
        return Task.FromResult(ReadingOf(expiryDate, strike, right, UnlistedOptionValuation.Of(UnlistedMarketAt(now), YearsUntil(expiryDate, now), strike, RightOf(right))));
    }

    public Task<UnlistedOptionReading> ValueUnlistedOptionAtVolatilityAsync(DateOnly expiryDate, double strike, OptionRightCode right, double volatility)
    {
        var now = timeProvider.GetUtcNow();
        return Task.FromResult(ReadingOf(expiryDate, strike, right, UnlistedOptionValuation.AtVolatility(UnlistedMarketAt(now), YearsUntil(expiryDate, now), strike, RightOf(right), volatility)));
    }

    private double YearsUntil(DateOnly expiryDate, DateTimeOffset now) => YearFraction.Actual365Fixed(now, ExpiresAt(expiryDate));

    private static OptionRight RightOf(OptionRightCode right) => right == OptionRightCode.Call ? OptionRight.Call : OptionRight.Put;

    private UnlistedMarket UnlistedMarketAt(DateTimeOffset now)
    {
        var eSsvi = latestComparison?.Comparison.Candidates.FirstOrDefault(candidate => candidate.Model == "eSSVI");
        return new UnlistedMarket(
            latestComparison?.Comparison.Surface,
            eSsvi?.ShareWithinTheSpread ?? double.NaN,
            ForwardCurveAt(now),
            compositeSpot.IndexAt(now)?.Price ?? double.NaN,
            latestPricingParameters?.RiskFreeRate ?? 0,
            latestPricingParameters?.DividendYield ?? 0);
    }

    private static UnlistedOptionReading ReadingOf(DateOnly expiryDate, double strike, OptionRightCode right, (UnlistedOptionValue? Value, UnlistedValuationRefusal? Refusal) valued) =>
        valued.Value is { } unlisted
            ? new UnlistedOptionReading(
                expiryDate,
                strike,
                right,
                null,
                unlisted.Valuation.TheoreticalValue,
                unlisted.Valuation.Delta,
                unlisted.Valuation.Gamma,
                unlisted.Valuation.Vega,
                unlisted.Valuation.Theta,
                unlisted.Volatility,
                unlisted.Forward,
                unlisted.Carry,
                unlisted.CarrySource.ToString(),
                unlisted.YearsToExpiry)
            : new UnlistedOptionReading(expiryDate, strike, right, valued.Refusal?.ToString());

    private IReadOnlyList<ExpiryForward> ForwardCurveAt(DateTimeOffset now) =>
        ForwardCurve.Of(
            latestMarketQuotes
                .Where(entry => entry.Value.LatestForward is not null)
                .Select(entry => (entry.Key.ExpiryDate, entry.Value.LatestForward!.Value)),
            compositeSpot.IndexAt(now)?.Price,
            now,
            options.Value.VenueOptionQuoteStalenessThreshold,
            ExpiresAt);

    private DateTimeOffset ExpiresAt(DateOnly expiryDate) => expirySchedule.ExpiresAt(this.GetPrimaryKeyString(), expiryDate);

    public Task<VenueHealthLine[]> DescribeVenuesAsync() =>
        Task.FromResult<VenueHealthLine[]>(
        [
            .. VenueHealthBoard.Of(
                compositeSpot.LatestByVenue,
                latestMarketQuotes.Select(entry => new VenueChainQuotedAt(entry.Key.Venue, entry.Key.ExpiryDate, entry.Value.LatestQuotedAt)),
                timeProvider.GetUtcNow(),
                options.Value.VenueQuoteStalenessThreshold,
                options.Value.VenueOptionQuoteStalenessThreshold)
            .Select(health => new VenueHealthLine(health.Venue, health.SpotPrice, health.SpotQuotedAt, health.IsSpotFresh, health.OptionsQuotedAt, health.QuotedExpiries, health.AreOptionsFresh)),
        ]);

    public async Task FollowOptionChainAsync(DateOnly expiryDate)
    {
        followedExpiries.Add(expiryDate);
        var optionChain = OptionChainGrainFor(expiryDate);
        if (latestPricingParameters is { } pricingParameters)
        {
            await optionChain.ApplyPricingParametersAsync(pricingParameters);
        }

        foreach (var (key, chainQuotes) in latestMarketQuotes)
        {
            if (key.ExpiryDate == expiryDate)
            {
                await optionChain.QuoteMarketAsync(chainQuotes.ToMarketQuotes(key.Venue));
            }
        }

        if (latestSpot is { } spot)
        {
            await optionChain.QuoteSpotAsync(spot.Price, spot.QuotedAt);
        }
    }

    public Task KeepFollowingOptionChainAsync(DateOnly expiryDate) =>
        followedExpiries.Contains(expiryDate) ? Task.CompletedTask : FollowOptionChainAsync(expiryDate);

    public Task UnfollowOptionChainAsync(DateOnly expiryDate)
    {
        followedExpiries.Remove(expiryDate);
        return Task.CompletedTask;
    }

    private async Task PublishConflatedSpotToFollowedChainsAsync(CancellationToken cancellationToken)
    {
        if (compositeSpot.IndexAt(timeProvider.GetUtcNow()) is not { } spot || spot == latestSpot)
        {
            return;
        }

        latestSpot = spot;
        metrics.RecordCompositeSpot(this.GetPrimaryKeyString(), compositeSpot.LastContributorCount);
        foreach (var expiryDate in followedExpiries)
        {
            await OptionChainGrainFor(expiryDate).QuoteSpotAsync(spot.Price, spot.QuotedAt);
        }
    }

    private IOptionChainGrain OptionChainGrainFor(DateOnly expiryDate) =>
        GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(this.GetPrimaryKeyString(), expiryDate));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stablecoin basis unavailable for {Underlying}; its tether venues keep their last conversion")]
    private partial void LogStablecoinBasisUnavailable(Exception exception, string underlying);
}
