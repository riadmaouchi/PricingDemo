using MarketHistory.Entities;

namespace MarketHistory.UseCases;

public interface IMarketRecorder
{
    Task<int> RecordSpotTicksAsync(IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken);

    Task<int> RecordOptionQuotesAsync(IReadOnlyList<RecordedOptionQuote> quotes, CancellationToken cancellationToken);

    Task<int> RecordTradedSecondsAsync(IReadOnlyList<RecordedTradedSecond> seconds, CancellationToken cancellationToken);
}

public interface IMarketHistory
{
    Task<IReadOnlyList<RecordedSpotTick>> SpotTicksAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    IAsyncEnumerable<RecordedSpotTick> LastSpotTickOfEachSecondAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<PeriodBenchmark> BenchmarkAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecordedOptionQuote>> OptionSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    IAsyncEnumerable<RecordedOptionQuote> OptionChainSamplesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecordedOptionQuote>> LatestOptionQuotesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecordedTradedSecond>> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> UnderlyingsRecordedAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}

public sealed record OptionQuoteLine(
    string VenueSymbol,
    decimal Strike,
    string Right,
    decimal? BidPrice,
    decimal? AskPrice,
    decimal? MarkPrice,
    double? MarkImpliedVolatility,
    DateTimeOffset? QuotedAt,
    decimal? BidAmount = null,
    decimal? AskAmount = null);

public sealed class RecordMarket(IMarketRecorder recorder)
{
    public Task<int> RecordSpotTickAsync(string underlyingSymbol, string venue, double price, DateTimeOffset quotedAt, CancellationToken cancellationToken) =>
        RecordedSpotTick.Of(underlyingSymbol, venue, price, quotedAt) is { } tick
            ? recorder.RecordSpotTicksAsync([tick], cancellationToken)
            : Task.FromResult(0);

    public Task<int> RecordTradedSecondAsync(
        string underlyingSymbol,
        string venue,
        DateTimeOffset startsAt,
        double volume,
        double low,
        double high,
        double volumeWeightedPrice,
        int tradeCount,
        CancellationToken cancellationToken) =>
        RecordedTradedSecond.Of(underlyingSymbol, venue, startsAt, volume, low, high, volumeWeightedPrice, tradeCount) is { } second
            ? recorder.RecordTradedSecondsAsync([second], cancellationToken)
            : Task.FromResult(0);

    public Task<int> RecordOptionChainAsync(
        string underlyingSymbol,
        DateOnly expiryDate,
        string venue,
        DateTimeOffset quotedAt,
        IReadOnlyList<OptionQuoteLine> lines,
        RecordedForward? forward,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(underlyingSymbol) || string.IsNullOrWhiteSpace(venue))
        {
            return Task.FromResult(0);
        }

        var underlying = underlyingSymbol.Trim().ToUpperInvariant();
        var venueName = venue.Trim().ToLowerInvariant();
        var samples = lines
            .Where(line => !string.IsNullOrWhiteSpace(line.VenueSymbol) && (line.BidPrice is not null || line.AskPrice is not null || line.MarkPrice is not null))
            .Select(line => new RecordedOptionQuote(
                underlying,
                expiryDate,
                venueName,
                line.VenueSymbol,
                line.Strike,
                line.Right,
                line.BidPrice,
                line.AskPrice,
                line.MarkPrice,
                line.MarkImpliedVolatility is { } volatility && double.IsFinite(volatility) ? volatility : null,
                RecordedOptionQuote.SecondOf(line.QuotedAt ?? quotedAt),
                line.BidAmount,
                line.AskAmount,
                forward))
            .DistinctBy(sample => (sample.VenueSymbol, sample.SampledAt))
            .ToList();
        return samples.Count == 0 ? Task.FromResult(0) : recorder.RecordOptionQuotesAsync(samples, cancellationToken);
    }
}

public sealed class ReadMarketHistory(IMarketHistory history)
{
    public Task<PeriodBenchmark> BenchmarkAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        HistoryPeriod.RefusalOf(from, before) is { } refusal
            ? throw new HistoryPeriodRefusedException(refusal)
            : history.BenchmarkAsync(underlyingSymbol.Trim().ToUpperInvariant(), from, before, cancellationToken);

    public IAsyncEnumerable<RecordedSpotTick> LastSpotTickOfEachSecondAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        HistoryPeriod.RefusalOf(from, before) is { } refusal
            ? throw new HistoryPeriodRefusedException(refusal)
            : history.LastSpotTickOfEachSecondAsync(underlyingSymbol.Trim().ToUpperInvariant(), from, before, cancellationToken);

    public Task<IReadOnlyList<RecordedSpotTick>> SpotTicksAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        HistoryPeriod.RefusalOf(from, before) is { } refusal
            ? throw new HistoryPeriodRefusedException(refusal)
            : history.SpotTicksAsync(underlyingSymbol.Trim().ToUpperInvariant(), from, before, cancellationToken);

    public IAsyncEnumerable<RecordedOptionQuote> OptionChainSamplesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        HistoryPeriod.RefusalOf(from, before) is { } refusal
            ? throw new HistoryPeriodRefusedException(refusal)
            : history.OptionChainSamplesAsync(underlyingSymbol.Trim().ToUpperInvariant(), expiryDate, from, before, cancellationToken);

    public async Task<IReadOnlyList<OptionMid>> OptionMidsAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset at, CancellationToken cancellationToken) =>
        OptionMid.Of(await history.LatestOptionQuotesAsync(underlyingSymbol.Trim().ToUpperInvariant(), expiryDate, at - OptionMid.OldestQuote, at, cancellationToken));

    public Task<IReadOnlyList<RecordedTradedSecond>> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        HistoryPeriod.RefusalOf(from, before) is { } refusal
            ? throw new HistoryPeriodRefusedException(refusal)
            : history.TradedSecondsAsync(underlyingSymbol.Trim().ToUpperInvariant(), from, before, cancellationToken);

    public async Task<IReadOnlyList<decimal>> VolumeProfileAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, int buckets, CancellationToken cancellationToken) =>
        buckets is < 1 or > TradedVolumeProfile.MostBuckets
            ? throw new HistoryPeriodRefusedException(HistoryPeriodRefusal.BucketsOutOfRange)
            : TradedVolumeProfile.Of(await TradedSecondsAsync(underlyingSymbol, from, before, cancellationToken), new HistoryPeriod(from, before), buckets);
}

public sealed class HistoryPeriodRefusedException(HistoryPeriodRefusal refusal)
    : Exception($"The period is refused: {refusal}.")
{
    public HistoryPeriodRefusal Refusal { get; } = refusal;
}
