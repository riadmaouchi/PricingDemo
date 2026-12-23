using MarketHistory.Adapters.Persistence;
using MarketHistory.Entities;
using MarketHistory.UseCases;
using Microsoft.EntityFrameworkCore;

namespace MarketHistory.Adapters.IntegrationTests;

[Collection(MarketHistoryDatabaseCollection.Name)]
public sealed class PostgresMarketRecorderTests(MarketHistoryDatabase database)
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_tick_received_from_both_feeders_of_a_pair_is_kept_once_and_read_back_in_time_order()
    {
        await using var context = database.NewContext();
        var record = new RecordMarket(new PostgresMarketRecorder(context));

        await record.RecordSpotTickAsync("PAIRCOIN", "kraken", 100.5, Morning.AddSeconds(2), TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("PAIRCOIN", "kraken", 100.5, Morning.AddSeconds(2), TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("PAIRCOIN", "coinbase", 99.5, Morning, TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("OTHERCOIN", "kraken", 1_000, Morning, TestContext.Current.CancellationToken);

        var ticks = await new PostgresMarketRecorder(context).SpotTicksAsync("PAIRCOIN", Morning, Morning.AddMinutes(1), TestContext.Current.CancellationToken);
        ticks.ShouldBe(
        [
            new RecordedSpotTick("PAIRCOIN", "coinbase", 99.5m, Morning),
            new RecordedSpotTick("PAIRCOIN", "kraken", 100.5m, Morning.AddSeconds(2)),
        ]);
        (await new ReadMarketHistory(new PostgresMarketRecorder(context)).BenchmarkAsync("paircoin", Morning, Morning.AddMinutes(1), TestContext.Current.CancellationToken))
            .ShouldBe(new PeriodBenchmark(100m, 2));
    }

    [Fact]
    public async Task An_option_keeps_one_sample_per_venue_and_second_whichever_replica_writes_it()
    {
        await using var first = database.NewContext();
        await using var second = database.NewContext();
        OptionQuoteLine Line(decimal bid) => new("SAMPLECOIN-25DEC26-100-C", 100m, "Call", bid, 0.06m, null, 0.6, Morning.AddMilliseconds(200));

        var written = await new RecordMarket(new PostgresMarketRecorder(first)).RecordOptionChainAsync("SAMPLECOIN", new DateOnly(2026, 12, 25), "deribit", Morning, [Line(0.05m)], null, TestContext.Current.CancellationToken);
        var duplicate = await new RecordMarket(new PostgresMarketRecorder(second)).RecordOptionChainAsync("SAMPLECOIN", new DateOnly(2026, 12, 25), "deribit", Morning, [Line(0.051m)], null, TestContext.Current.CancellationToken);
        await new RecordMarket(new PostgresMarketRecorder(second)).RecordOptionChainAsync("SAMPLECOIN", new DateOnly(2026, 12, 25), "okx", Morning, [Line(0.052m)], null, TestContext.Current.CancellationToken);

        (written, duplicate).ShouldBe((1, 0));
        var kept = await first.OptionQuotes.AsNoTracking().Where(quote => quote.UnderlyingSymbol == "SAMPLECOIN").OrderBy(quote => quote.Venue).ToListAsync(TestContext.Current.CancellationToken);
        kept.Select(quote => (quote.Venue, quote.BidPrice, quote.SampledAt)).ShouldBe([("deribit", 0.05m, Morning), ("okx", 0.052m, Morning)]);
        kept[0].MarkPrice.ShouldBeNull();
        kept[0].MarkImpliedVolatility.ShouldBe(0.6);
    }

    [Fact]
    public async Task The_sizes_and_the_forward_of_a_sample_are_read_back_as_recorded()
    {
        await using var context = database.NewContext();
        var record = new RecordMarket(new PostgresMarketRecorder(context));
        OptionQuoteLine sized = new("SIZEDCOIN-A", 100m, "Call", 0.05m, 0.06m, null, 0.6, Morning, 12.5m, 3m);
        var forward = new RecordedForward(101.75m, 101.5m, true);
        await record.RecordOptionChainAsync("SIZEDCOIN", new DateOnly(2026, 12, 25), "deribit", Morning, [sized], forward, TestContext.Current.CancellationToken);
        await record.RecordOptionChainAsync("SIZEDCOIN", new DateOnly(2026, 12, 25), "okx", Morning, [sized with { BidAmount = null, AskAmount = null }], null, TestContext.Current.CancellationToken);

        var samples = await new PostgresMarketRecorder(context).OptionSamplesAsync("SIZEDCOIN", Morning, Morning.AddMinutes(1), TestContext.Current.CancellationToken);

        samples.Select(sample => (sample.Venue, sample.BidAmount, sample.AskAmount, sample.Forward)).ShouldBe([("deribit", 12.5m, 3m, forward), ("okx", null, null, null)]);
    }

    [Fact]
    public async Task Every_table_of_the_history_is_a_hypertable_compressed_after_a_day_and_covered_by_the_retention()
    {
        await using var context = database.NewContext();
        var tables = context.Model.GetEntityTypes().Select(entity => entity.GetTableName()!).Order(StringComparer.Ordinal).ToArray();

        var compressedHypertables = await context.Database
            .SqlQueryRaw<string>("SELECT hypertable_name::text AS \"Value\" FROM timescaledb_information.hypertables WHERE hypertable_schema = 'market_history' AND compression_enabled")
            .ToListAsync(TestContext.Current.CancellationToken);
        var compressionJobs = await context.Database
            .SqlQueryRaw<string>("SELECT hypertable_name || ' after ' || (config ->> 'compress_after') AS \"Value\" FROM timescaledb_information.jobs WHERE proc_name = 'policy_compression' AND hypertable_schema = 'market_history'")
            .ToListAsync(TestContext.Current.CancellationToken);

        tables.ShouldContain("traded_seconds");
        compressedHypertables.Order(StringComparer.Ordinal).ShouldBe(tables);
        compressionJobs.Order(StringComparer.Ordinal).ShouldBe(tables.Select(table => $"{table} after 1 day"));
        MarketHistoryRetention.RecordedTables.Order(StringComparer.Ordinal).ShouldBe(tables);
    }

    [Fact]
    public async Task The_option_samples_of_a_period_are_read_back_in_time_venue_and_symbol_order()
    {
        await using var context = database.NewContext();
        var record = new RecordMarket(new PostgresMarketRecorder(context));
        OptionQuoteLine Line(string symbol, DateTimeOffset at) => new(symbol, 100m, "Call", 0.05m, 0.06m, null, 0.6, at);
        await record.RecordOptionChainAsync("READSAMPLES", new DateOnly(2026, 12, 25), "okx", Morning, [Line("READSAMPLES-B", Morning)], null, TestContext.Current.CancellationToken);
        await record.RecordOptionChainAsync("READSAMPLES", new DateOnly(2026, 12, 25), "deribit", Morning, [Line("READSAMPLES-A", Morning), Line("READSAMPLES-A", Morning.AddMinutes(2))], null, TestContext.Current.CancellationToken);

        var samples = await new PostgresMarketRecorder(context).OptionSamplesAsync("READSAMPLES", Morning, Morning.AddMinutes(1), TestContext.Current.CancellationToken);

        samples.Select(sample => (sample.Venue, sample.VenueSymbol, sample.SampledAt)).ShouldBe([("deribit", "READSAMPLES-A", Morning), ("okx", "READSAMPLES-B", Morning)]);
        samples.ShouldAllBe(sample => sample.MarkPrice == null && sample.BidPrice == 0.05m);
    }

    [Fact]
    public async Task The_underlyings_recorded_in_a_period_are_read_from_spot_ticks_and_option_samples_once_each()
    {
        var day = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
        await using var context = database.NewContext();
        var record = new RecordMarket(new PostgresMarketRecorder(context));
        await record.RecordSpotTickAsync("LISTEDSPOT", "kraken", 10, day.AddHours(1), TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("LISTEDSPOT", "coinbase", 10, day.AddHours(2), TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("NEXTDAYSPOT", "kraken", 10, day.AddDays(1), TestContext.Current.CancellationToken);
        await record.RecordOptionChainAsync(
            "LISTEDOPTION",
            new DateOnly(2026, 12, 25),
            "deribit",
            day.AddHours(3),
            [new OptionQuoteLine("LISTEDOPTION-25DEC26-100-C", 100m, "Call", 0.05m, 0.06m, null, 0.6, day.AddHours(3))],
            null,
            TestContext.Current.CancellationToken);

        var underlyings = await new PostgresMarketRecorder(context).UnderlyingsRecordedAsync(day, day.AddDays(1), TestContext.Current.CancellationToken);

        underlyings.ShouldBe(["LISTEDOPTION", "LISTEDSPOT"]);
    }

    [Fact]
    public async Task A_traded_second_from_both_feeders_of_a_pair_is_kept_once_with_the_larger_volume()
    {
        await using var context = database.NewContext();
        var record = new RecordMarket(new PostgresMarketRecorder(context));
        var second = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

        await record.RecordTradedSecondAsync("VOLUMECOIN", "binance", second, 2, 100, 102, 101, 3, TestContext.Current.CancellationToken);
        await record.RecordTradedSecondAsync("VOLUMECOIN", "binance", second, 1.5, 100, 101, 100.5, 2, TestContext.Current.CancellationToken);
        await record.RecordTradedSecondAsync("VOLUMECOIN", "binance", second, 2.5, 99, 102, 100.8, 4, TestContext.Current.CancellationToken);
        await record.RecordTradedSecondAsync("VOLUMECOIN", "coinbase", second, 1, 100, 100, 100, 1, TestContext.Current.CancellationToken);

        var kept = await context.TradedSeconds.AsNoTracking()
            .Where(traded => traded.UnderlyingSymbol == "VOLUMECOIN")
            .OrderBy(traded => traded.Venue)
            .Select(traded => new { traded.Venue, traded.Volume, traded.Low, traded.TradeCount })
            .ToListAsync(TestContext.Current.CancellationToken);
        kept.Select(traded => (traded.Venue, traded.Volume, traded.Low, traded.TradeCount)).ShouldBe([("binance", 2.5m, 99m, 4), ("coinbase", 1m, 100m, 1)]);
        (await new PostgresMarketRecorder(context).TradedSecondsAsync("VOLUMECOIN", second, second.AddSeconds(1), TestContext.Current.CancellationToken)).ShouldBe(
        [
            new RecordedTradedSecond("VOLUMECOIN", "binance", second, 2.5m, 99m, 102m, 100.8m, 4),
            new RecordedTradedSecond("VOLUMECOIN", "coinbase", second, 1m, 100m, 100m, 100m, 1),
        ]);
        (await new PostgresMarketRecorder(context).TradedSecondsAsync("VOLUMECOIN", second.AddSeconds(1), second.AddDays(1), TestContext.Current.CancellationToken)).ShouldBeEmpty();
        (await new PostgresMarketRecorder(context).UnderlyingsRecordedAsync(second, second.AddSeconds(1), TestContext.Current.CancellationToken)).ShouldContain("VOLUMECOIN");
    }
}
