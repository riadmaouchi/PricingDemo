using MarketHistory.Entities;
using MarketHistory.UseCases;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketHistory.Adapters.Persistence;

public sealed class PostgresMarketRecorder(MarketHistoryDbContext context) : IMarketRecorder, IMarketHistory
{
    private const string InsertSpotTicks =
        $"""
        INSERT INTO {MarketHistoryDatabaseSchema.Name}.{MarketHistoryDatabaseSchema.SpotTicks} (underlying_symbol, venue, price, quoted_at)
        SELECT * FROM unnest(@underlyings, @venues, @prices, @quoted)
        ON CONFLICT DO NOTHING
        """;

    private const string InsertOptionQuotes =
        $"""
        INSERT INTO {MarketHistoryDatabaseSchema.Name}.{MarketHistoryDatabaseSchema.OptionQuotes}
            (underlying_symbol, expiry_date, venue, venue_symbol, strike, "right", bid_price, ask_price, mark_price, mark_implied_volatility, sampled_at,
             bid_amount, ask_amount, forward_price, forward_index_price, is_forward_futures_price)
        SELECT * FROM unnest(@underlyings, @expiries, @venues, @symbols, @strikes, @rights, @bids, @asks, @marks, @volatilities, @sampled,
            @bidAmounts, @askAmounts, @forwards, @forwardIndexes, @futuresForwards)
        ON CONFLICT DO NOTHING
        """;

    private const string UpsertTradedSeconds =
        $"""
        INSERT INTO {MarketHistoryDatabaseSchema.Name}.{MarketHistoryDatabaseSchema.TradedSeconds}
            (underlying_symbol, venue, starts_at, volume, low, high, volume_weighted_price, trade_count)
        SELECT * FROM unnest(@underlyings, @venues, @starts, @volumes, @lows, @highs, @weighted, @counts)
        ON CONFLICT (underlying_symbol, venue, starts_at) DO UPDATE
            SET volume = excluded.volume, low = excluded.low, high = excluded.high,
                volume_weighted_price = excluded.volume_weighted_price, trade_count = excluded.trade_count
            WHERE excluded.volume > {MarketHistoryDatabaseSchema.TradedSeconds}.volume
        """;

    private const string LastSpotTickOfEachSecond =
        $$"""
        SELECT underlying_symbol, last(venue, quoted_at) AS venue, last(price, quoted_at) AS price, max(quoted_at) AS quoted_at
        FROM {{MarketHistoryDatabaseSchema.Name}}.{{MarketHistoryDatabaseSchema.SpotTicks}}
        WHERE underlying_symbol = {0} AND quoted_at >= {1} AND quoted_at < {2}
        GROUP BY underlying_symbol, time_bucket(INTERVAL '1 second', quoted_at)
        ORDER BY max(quoted_at)
        """;

    private const string LatestQuoteOfEachVenueSymbol =
        $$"""
        SELECT DISTINCT ON (venue, venue_symbol) *
        FROM {{MarketHistoryDatabaseSchema.Name}}.{{MarketHistoryDatabaseSchema.OptionQuotes}}
        WHERE underlying_symbol = {0} AND expiry_date = {1} AND sampled_at > {2} AND sampled_at <= {3}
        ORDER BY venue, venue_symbol, sampled_at DESC
        """;

    public Task<int> RecordTradedSecondsAsync(IReadOnlyList<RecordedTradedSecond> seconds, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(
            UpsertTradedSeconds,
            [
                new NpgsqlParameter("underlyings", seconds.Select(second => second.UnderlyingSymbol).ToArray()),
                new NpgsqlParameter("venues", seconds.Select(second => second.Venue).ToArray()),
                new NpgsqlParameter("starts", seconds.Select(second => second.StartsAt.ToUniversalTime()).ToArray()),
                new NpgsqlParameter("volumes", seconds.Select(second => second.Volume).ToArray()),
                new NpgsqlParameter("lows", seconds.Select(second => second.Low).ToArray()),
                new NpgsqlParameter("highs", seconds.Select(second => second.High).ToArray()),
                new NpgsqlParameter("weighted", seconds.Select(second => second.VolumeWeightedPrice).ToArray()),
                new NpgsqlParameter("counts", seconds.Select(second => second.TradeCount).ToArray()),
            ],
            cancellationToken);

    public Task<int> RecordSpotTicksAsync(IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(
            InsertSpotTicks,
            [
                new NpgsqlParameter("underlyings", ticks.Select(tick => tick.UnderlyingSymbol).ToArray()),
                new NpgsqlParameter("venues", ticks.Select(tick => tick.Venue).ToArray()),
                new NpgsqlParameter("prices", ticks.Select(tick => tick.Price).ToArray()),
                new NpgsqlParameter("quoted", ticks.Select(tick => tick.QuotedAt.ToUniversalTime()).ToArray()),
            ],
            cancellationToken);

    public Task<int> RecordOptionQuotesAsync(IReadOnlyList<RecordedOptionQuote> quotes, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(
            InsertOptionQuotes,
            [
                new NpgsqlParameter("underlyings", quotes.Select(quote => quote.UnderlyingSymbol).ToArray()),
                new NpgsqlParameter("expiries", quotes.Select(quote => quote.ExpiryDate).ToArray()),
                new NpgsqlParameter("venues", quotes.Select(quote => quote.Venue).ToArray()),
                new NpgsqlParameter("symbols", quotes.Select(quote => quote.VenueSymbol).ToArray()),
                new NpgsqlParameter("strikes", quotes.Select(quote => quote.Strike).ToArray()),
                new NpgsqlParameter("rights", quotes.Select(quote => quote.Right).ToArray()),
                new NpgsqlParameter("bids", quotes.Select(quote => quote.BidPrice).ToArray()),
                new NpgsqlParameter("asks", quotes.Select(quote => quote.AskPrice).ToArray()),
                new NpgsqlParameter("marks", quotes.Select(quote => quote.MarkPrice).ToArray()),
                new NpgsqlParameter("volatilities", quotes.Select(quote => quote.MarkImpliedVolatility).ToArray()),
                new NpgsqlParameter("sampled", quotes.Select(quote => quote.SampledAt.ToUniversalTime()).ToArray()),
                new NpgsqlParameter("bidAmounts", quotes.Select(quote => quote.BidAmount).ToArray()),
                new NpgsqlParameter("askAmounts", quotes.Select(quote => quote.AskAmount).ToArray()),
                new NpgsqlParameter("forwards", quotes.Select(quote => quote.Forward?.Price).ToArray()),
                new NpgsqlParameter("forwardIndexes", quotes.Select(quote => quote.Forward?.IndexPrice).ToArray()),
                new NpgsqlParameter("futuresForwards", quotes.Select(quote => quote.Forward?.IsFuturesPrice).ToArray()),
            ],
            cancellationToken);

    public async Task<IReadOnlyList<RecordedSpotTick>> SpotTicksAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var records = await context.SpotTicks.AsNoTracking()
            .Where(tick => tick.UnderlyingSymbol == underlyingSymbol && tick.QuotedAt >= from && tick.QuotedAt < before)
            .OrderBy(tick => tick.QuotedAt)
            .ThenBy(tick => tick.Venue)
            .ToListAsync(cancellationToken);
        return [.. records.Select(tick => new RecordedSpotTick(tick.UnderlyingSymbol, tick.Venue, tick.Price, tick.QuotedAt))];
    }

    public IAsyncEnumerable<RecordedSpotTick> LastSpotTickOfEachSecondAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        context.SpotTicks
            .FromSqlRaw(
                LastSpotTickOfEachSecond,
                underlyingSymbol,
                from.ToUniversalTime(),
                before.ToUniversalTime())
            .AsNoTracking()
            .AsAsyncEnumerable()
            .Select(tick => new RecordedSpotTick(tick.UnderlyingSymbol, tick.Venue, tick.Price, tick.QuotedAt));

    public async Task<PeriodBenchmark> BenchmarkAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        await context.SpotTicks
            .Where(tick => tick.UnderlyingSymbol == underlyingSymbol && tick.QuotedAt >= from && tick.QuotedAt < before)
            .GroupBy(tick => tick.UnderlyingSymbol)
            .Select(ticks => new PeriodBenchmark(ticks.Average(tick => tick.Price), ticks.Count()))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RecordedTradedSecond>> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var records = await context.TradedSeconds.AsNoTracking()
            .Where(second => second.UnderlyingSymbol == underlyingSymbol && second.StartsAt >= from && second.StartsAt < before)
            .OrderBy(second => second.StartsAt)
            .ThenBy(second => second.Venue)
            .ToListAsync(cancellationToken);
        return
        [
            .. records.Select(second => new RecordedTradedSecond(
                second.UnderlyingSymbol,
                second.Venue,
                second.StartsAt,
                second.Volume,
                second.Low,
                second.High,
                second.VolumeWeightedPrice,
                second.TradeCount)),
        ];
    }

    public async Task<IReadOnlyList<string>> UnderlyingsRecordedAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var spot = await context.SpotTicks.AsNoTracking()
            .Where(tick => tick.QuotedAt >= from && tick.QuotedAt < before)
            .Select(tick => tick.UnderlyingSymbol)
            .Distinct()
            .ToListAsync(cancellationToken);
        var options = await context.OptionQuotes.AsNoTracking()
            .Where(quote => quote.SampledAt >= from && quote.SampledAt < before)
            .Select(quote => quote.UnderlyingSymbol)
            .Distinct()
            .ToListAsync(cancellationToken);
        var traded = await context.TradedSeconds.AsNoTracking()
            .Where(second => second.StartsAt >= from && second.StartsAt < before)
            .Select(second => second.UnderlyingSymbol)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. spot.Union(options).Union(traded).Order(StringComparer.Ordinal)];
    }

    public async Task<IReadOnlyList<RecordedOptionQuote>> OptionSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var records = await context.OptionQuotes.AsNoTracking()
            .Where(quote => quote.UnderlyingSymbol == underlyingSymbol && quote.SampledAt >= from && quote.SampledAt < before)
            .OrderBy(quote => quote.SampledAt)
            .ThenBy(quote => quote.Venue)
            .ThenBy(quote => quote.VenueSymbol)
            .ToListAsync(cancellationToken);
        return [.. records.Select(SampleOf)];
    }

    public IAsyncEnumerable<RecordedOptionQuote> OptionChainSamplesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        context.OptionQuotes.AsNoTracking()
            .Where(quote => quote.UnderlyingSymbol == underlyingSymbol && quote.ExpiryDate == expiryDate && quote.SampledAt >= from && quote.SampledAt < before)
            .OrderBy(quote => quote.SampledAt)
            .ThenBy(quote => quote.Venue)
            .ThenBy(quote => quote.VenueSymbol)
            .AsAsyncEnumerable()
            .Select(SampleOf);

    public async Task<IReadOnlyList<RecordedOptionQuote>> LatestOptionQuotesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var records = await context.OptionQuotes
            .FromSqlRaw(LatestQuoteOfEachVenueSymbol, underlyingSymbol, expiryDate, after.ToUniversalTime(), until.ToUniversalTime())
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return [.. records.Select(SampleOf)];
    }

    private static RecordedOptionQuote SampleOf(OptionQuoteRecord quote) =>
        new(
            quote.UnderlyingSymbol,
            quote.ExpiryDate,
            quote.Venue,
            quote.VenueSymbol,
            quote.Strike,
            quote.Right,
            quote.BidPrice,
            quote.AskPrice,
            quote.MarkPrice,
            quote.MarkImpliedVolatility,
            quote.SampledAt,
            quote.BidAmount,
            quote.AskAmount,
            RecordedForward.Of(quote.ForwardPrice, quote.ForwardIndexPrice, quote.IsForwardFuturesPrice is true));
}
