using MarketHistory.Entities;
using MarketHistory.UseCases;

namespace MarketHistory.Tests;

public sealed class RecordMarketTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private sealed class RecordedMarket : IMarketRecorder, IMarketHistory
    {
        public int OptionWrites { get; private set; }

        public List<RecordedSpotTick> Ticks { get; } = [];

        public List<RecordedOptionQuote> Quotes { get; } = [];

        public List<RecordedTradedSecond> TradedSeconds { get; } = [];

        public Task<int> RecordTradedSecondsAsync(IReadOnlyList<RecordedTradedSecond> seconds, CancellationToken cancellationToken)
        {
            TradedSeconds.AddRange(seconds);
            return Task.FromResult(seconds.Count);
        }

        public Task<int> RecordSpotTicksAsync(IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken)
        {
            Ticks.AddRange(ticks);
            return Task.FromResult(ticks.Count);
        }

        public Task<int> RecordOptionQuotesAsync(IReadOnlyList<RecordedOptionQuote> quotes, CancellationToken cancellationToken)
        {
            OptionWrites++;
            Quotes.AddRange(quotes);
            return Task.FromResult(quotes.Count);
        }

        public IAsyncEnumerable<RecordedSpotTick> LastSpotTickOfEachSecondAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Between(underlyingSymbol, from, before).GroupBy(tick => RecordedOptionQuote.SecondOf(tick.QuotedAt)).Select(second => second.Last()).ToAsyncEnumerable();

        public Task<PeriodBenchmark> BenchmarkAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
        {
            var ticks = Between(underlyingSymbol, from, before).ToArray();
            return Task.FromResult(new PeriodBenchmark(ticks.Length == 0 ? null : ticks.Average(tick => tick.Price), ticks.Length));
        }

        private IEnumerable<RecordedSpotTick> Between(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before) =>
            Ticks.Where(tick => tick.UnderlyingSymbol == underlyingSymbol && tick.QuotedAt >= from && tick.QuotedAt < before);

        public Task<IReadOnlyList<RecordedSpotTick>> SpotTicksAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedSpotTick>>([.. Between(underlyingSymbol, from, before)]);

        public Task<IReadOnlyList<RecordedOptionQuote>> OptionSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedOptionQuote>>([.. Quotes.Where(quote => quote.UnderlyingSymbol == underlyingSymbol && quote.SampledAt >= from && quote.SampledAt < before)]);

        public Task<IReadOnlyList<RecordedOptionQuote>> LatestOptionQuotesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedOptionQuote>>([.. Quotes
                .Where(quote => quote.UnderlyingSymbol == underlyingSymbol && quote.ExpiryDate == expiryDate && quote.SampledAt > after && quote.SampledAt <= until)
                .GroupBy(quote => (quote.Venue, quote.VenueSymbol))
                .Select(quotes => quotes.MaxBy(quote => quote.SampledAt)!)]);

        public IAsyncEnumerable<RecordedOptionQuote> OptionChainSamplesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Quotes.Where(quote => quote.UnderlyingSymbol == underlyingSymbol && quote.ExpiryDate == expiryDate && quote.SampledAt >= from && quote.SampledAt < before).ToAsyncEnumerable();

        public Task<IReadOnlyList<RecordedTradedSecond>> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedTradedSecond>>([.. TradedSeconds.Where(second => second.UnderlyingSymbol == underlyingSymbol && second.StartsAt >= from && second.StartsAt < before)]);

        public Task<IReadOnlyList<string>> UnderlyingsRecordedAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([.. Ticks.Select(tick => tick.UnderlyingSymbol).Distinct()]);
    }

    private static OptionQuoteLine Line(string symbol, DateTimeOffset? quotedAt, decimal? bid = 0.05m) =>
        new(symbol, 100_000m, "Call", bid, 0.06m, 0.055m, 0.6, quotedAt);

    [Fact]
    public async Task A_sample_keeps_the_sizes_shown_and_the_forward_its_venue_quoted_with_the_chain()
    {
        var market = new RecordedMarket();

        await new RecordMarket(market).RecordOptionChainAsync(
            "BTC", new DateOnly(2026, 12, 25), "deribit", Morning, [Line("A", Morning) with { BidAmount = 12.5m, AskAmount = 3m }], new RecordedForward(100_250m, 100_000m, true), TestContext.Current.CancellationToken);

        var sample = market.Quotes.ShouldHaveSingleItem();
        (sample.BidAmount, sample.AskAmount, sample.Forward).ShouldBe((12.5m, 3m, new RecordedForward(100_250m, 100_000m, true)));
    }

    [Fact]
    public void A_forward_without_a_price_or_its_index_is_no_forward()
    {
        RecordedForward.Of(100_250m, 100_000m, false).ShouldBe(new RecordedForward(100_250m, 100_000m, false));
        RecordedForward.Of(null, 100_000m, true).ShouldBeNull();
        RecordedForward.Of(100_250m, null, true).ShouldBeNull();
        RecordedForward.Of(0m, 100_000m, true).ShouldBeNull();
        RecordedForward.Of(100_250m, 0m, true).ShouldBeNull();
    }

    [Fact]
    public async Task A_venue_spot_tick_is_kept_as_quoted_and_a_tick_without_a_price_or_a_name_is_not()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);

        (await record.RecordSpotTickAsync(" btc ", " Kraken ", 60_000.5, Morning.ToOffset(TimeSpan.FromHours(2)), TestContext.Current.CancellationToken)).ShouldBe(1);
        (await record.RecordSpotTickAsync("BTC", "kraken", double.NaN, Morning, TestContext.Current.CancellationToken)).ShouldBe(0);
        (await record.RecordSpotTickAsync("BTC", "kraken", 0, Morning, TestContext.Current.CancellationToken)).ShouldBe(0);
        (await record.RecordSpotTickAsync(" ", "kraken", 60_000, Morning, TestContext.Current.CancellationToken)).ShouldBe(0);
        (await record.RecordSpotTickAsync("BTC", "", 60_000, Morning, TestContext.Current.CancellationToken)).ShouldBe(0);

        var tick = market.Ticks.ShouldHaveSingleItem();
        tick.ShouldBe(new RecordedSpotTick("BTC", "kraken", 60_000.5m, Morning));
        tick.QuotedAt.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public async Task An_option_chain_is_sampled_per_option_and_second_keeping_the_first_quote_of_each_second()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);
        var lines = new[]
        {
            Line("BTC-25DEC26-100000-C", Morning.AddMilliseconds(100)),
            Line("BTC-25DEC26-100000-C", Morning.AddMilliseconds(900), bid: 0.051m),
            Line("BTC-25DEC26-100000-C", Morning.AddMilliseconds(1_100)),
            Line("BTC-25DEC26-110000-C", null),
            Line("BTC-25DEC26-120000-C", Morning, bid: null) with { AskPrice = null, MarkPrice = null },
            Line("BTC-25DEC26-130000-C", Morning) with { AskPrice = null, MarkPrice = null },
            Line("BTC-25DEC26-140000-C", Morning, bid: null) with { MarkPrice = null },
            Line("BTC-25DEC26-150000-C", Morning, bid: null) with { AskPrice = null },
            Line(" ", Morning),
        };

        var recorded = await record.RecordOptionChainAsync(" btc ", new DateOnly(2026, 12, 25), " Deribit ", Morning.AddMilliseconds(400), lines, null, TestContext.Current.CancellationToken);

        recorded.ShouldBe(6);
        market.Quotes.Select(quote => (quote.VenueSymbol, quote.SampledAt, quote.BidPrice)).ShouldBe(
        [
            ("BTC-25DEC26-100000-C", Morning, 0.05m),
            ("BTC-25DEC26-100000-C", Morning.AddSeconds(1), 0.05m),
            ("BTC-25DEC26-110000-C", Morning, 0.05m),
            ("BTC-25DEC26-130000-C", Morning, 0.05m),
            ("BTC-25DEC26-140000-C", Morning, null),
            ("BTC-25DEC26-150000-C", Morning, null),
        ]);
        market.Quotes.ShouldAllBe(quote => quote.UnderlyingSymbol == "BTC" && quote.Venue == "deribit" && quote.ExpiryDate == new DateOnly(2026, 12, 25));
    }

    [Fact]
    public async Task A_chain_without_a_name_or_a_quote_records_nothing_and_a_volatility_that_is_no_number_is_kept_empty()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);

        (await record.RecordOptionChainAsync("", new DateOnly(2026, 12, 25), "deribit", Morning, [Line("A", Morning)], null, TestContext.Current.CancellationToken)).ShouldBe(0);
        (await record.RecordOptionChainAsync("BTC", new DateOnly(2026, 12, 25), " ", Morning, [Line("A", Morning)], null, TestContext.Current.CancellationToken)).ShouldBe(0);
        (await record.RecordOptionChainAsync("BTC", new DateOnly(2026, 12, 25), "deribit", Morning, [], null, TestContext.Current.CancellationToken)).ShouldBe(0);
        market.OptionWrites.ShouldBe(0);
        (await record.RecordOptionChainAsync("BTC", new DateOnly(2026, 12, 25), "deribit", Morning, [Line("A", Morning) with { MarkImpliedVolatility = double.NaN }], null, TestContext.Current.CancellationToken)).ShouldBe(1);

        market.Quotes.ShouldHaveSingleItem().MarkImpliedVolatility.ShouldBeNull();
    }

    [Fact]
    public async Task The_benchmark_of_a_period_is_the_time_weighted_price_of_the_ticks_it_holds()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);
        await record.RecordSpotTickAsync("BTC", "kraken", 100, Morning, TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("BTC", "coinbase", 110, Morning.AddMinutes(1), TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("BTC", "kraken", 500, Morning.AddMinutes(5), TestContext.Current.CancellationToken);
        await record.RecordSpotTickAsync("ETH", "kraken", 3_000, Morning.AddMinutes(1), TestContext.Current.CancellationToken);
        var read = new ReadMarketHistory(market);

        (await read.BenchmarkAsync(" btc ", Morning, Morning.AddMinutes(5), TestContext.Current.CancellationToken)).ShouldBe(new PeriodBenchmark(105m, 2));
        (await read.BenchmarkAsync("BTC", Morning.AddHours(1), Morning.AddHours(2), TestContext.Current.CancellationToken)).ShouldBe(new PeriodBenchmark(null, 0));
    }

    [Fact]
    public async Task A_reading_covers_a_period_that_starts_before_it_ends_and_lasts_a_month_at_most()
    {
        var read = new ReadMarketHistory(new RecordedMarket());

        (await Should.ThrowAsync<HistoryPeriodRefusedException>(() => read.SpotTicksAsync("BTC", Morning, Morning, TestContext.Current.CancellationToken)))
            .Refusal.ShouldBe(HistoryPeriodRefusal.EndsBeforeItStarts);
        var tooLong = await Should.ThrowAsync<HistoryPeriodRefusedException>(() => read.BenchmarkAsync("BTC", Morning, Morning.Add(HistoryPeriod.LongestReading).AddTicks(1), TestContext.Current.CancellationToken));
        (tooLong.Refusal, tooLong.Message).ShouldBe((HistoryPeriodRefusal.LongerThanAReading, "The period is refused: LongerThanAReading."));
        (await read.SpotTicksAsync("BTC", Morning, Morning.Add(HistoryPeriod.LongestReading), TestContext.Current.CancellationToken)).ShouldBeEmpty();
        (await Should.ThrowAsync<HistoryPeriodRefusedException>(() => read.TradedSecondsAsync("BTC", Morning, Morning, TestContext.Current.CancellationToken)))
            .Refusal.ShouldBe(HistoryPeriodRefusal.EndsBeforeItStarts);
    }

    [Fact]
    public async Task The_spot_of_a_period_is_read_once_per_second_within_the_same_limits()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);
        foreach (var (milliseconds, price) in new[] { (0, 100d), (900, 101d), (1_000, 102d) })
        {
            await record.RecordSpotTickAsync("BTC", "kraken", price, Morning.AddMilliseconds(milliseconds), TestContext.Current.CancellationToken);
        }

        var read = new ReadMarketHistory(market);

        (await read.LastSpotTickOfEachSecondAsync(" btc ", Morning, Morning.AddMinutes(1), TestContext.Current.CancellationToken).Select(tick => tick.Price).ToArrayAsync(TestContext.Current.CancellationToken))
            .ShouldBe([101m, 102m]);
        Should.Throw<HistoryPeriodRefusedException>(() => read.LastSpotTickOfEachSecondAsync("BTC", Morning, Morning, TestContext.Current.CancellationToken))
            .Refusal.ShouldBe(HistoryPeriodRefusal.EndsBeforeItStarts);
    }

    [Fact]
    public async Task The_quotes_of_one_option_chain_are_read_within_the_same_limits()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);
        var christmas = new DateOnly(2026, 12, 25);
        OptionQuoteLine line = new("BTC-A", 100m, "Call", 1m, 2m, null, null, Morning);
        await record.RecordOptionChainAsync("BTC", christmas, "deribit", Morning, [line], null, TestContext.Current.CancellationToken);
        await record.RecordOptionChainAsync("BTC", christmas.AddDays(7), "deribit", Morning, [line with { VenueSymbol = "BTC-B" }], null, TestContext.Current.CancellationToken);
        var read = new ReadMarketHistory(market);

        (await read.OptionChainSamplesAsync(" btc ", christmas, Morning, Morning.AddMinutes(1), TestContext.Current.CancellationToken).Select(sample => sample.VenueSymbol).ToArrayAsync(TestContext.Current.CancellationToken))
            .ShouldBe(["BTC-A"]);
        Should.Throw<HistoryPeriodRefusedException>(() => read.OptionChainSamplesAsync("BTC", christmas, Morning, Morning, TestContext.Current.CancellationToken))
            .Refusal.ShouldBe(HistoryPeriodRefusal.EndsBeforeItStarts);
    }

    [Fact]
    public async Task The_mid_of_an_option_at_an_instant_is_read_from_quotes_of_the_five_minutes_before_it()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);
        var christmas = new DateOnly(2026, 12, 25);
        OptionQuoteLine quoted = new("BTC-A", 90_000m, "Call", 100m, 120m, null, null, Morning);
        await record.RecordOptionChainAsync("BTC", christmas, "deribit", Morning, [quoted, quoted with { BidPrice = 200m, AskPrice = 220m, QuotedAt = Morning.AddSeconds(1) }], null, TestContext.Current.CancellationToken);
        var read = new ReadMarketHistory(market);

        async Task<decimal[]> MidsAt(DateTimeOffset at) => [.. (await read.OptionMidsAsync(" btc ", christmas, at, TestContext.Current.CancellationToken)).Select(mid => mid.Price)];

        (await MidsAt(Morning)).ShouldBe([110m]);
        (await MidsAt(Morning.AddMinutes(5))).ShouldBe([210m]);
        (await MidsAt(Morning.AddMinutes(5).AddSeconds(1))).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_traded_seconds_of_a_period_are_read_for_its_underlying_whatever_the_case()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);
        await record.RecordTradedSecondAsync("BTC", "binance", Morning, 2.5, 99, 101, 100, 7, TestContext.Current.CancellationToken);
        await record.RecordTradedSecondAsync("BTC", "binance", Morning.AddMinutes(1), 1, 99, 101, 100, 1, TestContext.Current.CancellationToken);

        (await new ReadMarketHistory(market).TradedSecondsAsync(" btc ", Morning, Morning.AddMinutes(1), TestContext.Current.CancellationToken))
            .ShouldBe([new RecordedTradedSecond("BTC", "binance", Morning, 2.5m, 99m, 101m, 100m, 7)]);
    }

    [Fact]
    public async Task The_volume_profile_of_a_period_sums_what_every_venue_traded_in_each_equal_part_of_it()
    {
        var market = new RecordedMarket();
        var record = new RecordMarket(market);
        foreach (var (venue, second, volume) in new[] { ("binance", 0, 1d), ("coinbase", 0, 2d), ("binance", 299, 4d), ("binance", 300, 8d), ("binance", 899, 16d), ("binance", 900, 32d) })
        {
            await record.RecordTradedSecondAsync("BTC", venue, Morning.AddSeconds(second), volume, 99, 101, 100, 1, TestContext.Current.CancellationToken);
        }

        var read = new ReadMarketHistory(market);

        (await read.VolumeProfileAsync("btc", Morning, Morning.AddMinutes(15), 3, TestContext.Current.CancellationToken)).ShouldBe([7m, 8m, 16m]);
        (await read.VolumeProfileAsync("ETH", Morning, Morning.AddMinutes(15), 2, TestContext.Current.CancellationToken)).ShouldBe([0m, 0m]);
        (await read.VolumeProfileAsync("BTC", Morning, Morning.AddMinutes(15), TradedVolumeProfile.MostBuckets, TestContext.Current.CancellationToken)).Count.ShouldBe(500);
        foreach (var buckets in new[] { 0, TradedVolumeProfile.MostBuckets + 1 })
        {
            (await Should.ThrowAsync<HistoryPeriodRefusedException>(() => read.VolumeProfileAsync("BTC", Morning, Morning.AddMinutes(15), buckets, TestContext.Current.CancellationToken)))
                .Refusal.ShouldBe(HistoryPeriodRefusal.BucketsOutOfRange);
        }

        (await Should.ThrowAsync<HistoryPeriodRefusedException>(() => read.VolumeProfileAsync("BTC", Morning, Morning, 1, TestContext.Current.CancellationToken)))
            .Refusal.ShouldBe(HistoryPeriodRefusal.EndsBeforeItStarts);
    }

    [Fact]
    public void A_quote_is_sampled_on_the_second_it_falls_in_whatever_its_offset()
    {
        RecordedOptionQuote.SecondOf(Morning.AddMilliseconds(999)).ShouldBe(Morning);
        RecordedOptionQuote.SecondOf(Morning.ToOffset(TimeSpan.FromHours(-5)).AddSeconds(1)).ShouldBe(Morning.AddSeconds(1));
        RecordedOptionQuote.SecondOf(Morning.AddSeconds(1).AddTicks(-1)).Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public async Task A_traded_second_is_kept_on_its_whole_second_with_its_names_normalised()
    {
        var market = new RecordedMarket();

        (await new RecordMarket(market).RecordTradedSecondAsync(" btc ", " Binance ", Morning.AddMilliseconds(700), 2.5, 59_990, 60_010, 60_001.5, 7, TestContext.Current.CancellationToken)).ShouldBe(1);

        market.TradedSeconds.ShouldBe([new RecordedTradedSecond("BTC", "binance", Morning, 2.5m, 59_990m, 60_010m, 60_001.5m, 7)]);
    }

    [Theory]
    [InlineData("", "binance", 1.0, 100.0, 102.0, 101.0, 1)]
    [InlineData("BTC", " ", 1.0, 100.0, 102.0, 101.0, 1)]
    [InlineData("BTC", "binance", 0.0, 100.0, 102.0, 101.0, 1)]
    [InlineData("BTC", "binance", double.NaN, 100.0, 102.0, 101.0, 1)]
    [InlineData("BTC", "binance", 1.0, 0.0, 102.0, 101.0, 1)]
    [InlineData("BTC", "binance", 1.0, double.PositiveInfinity, 102.0, 101.0, 1)]
    [InlineData("BTC", "binance", 1.0, 103.0, 102.0, 102.5, 1)]
    [InlineData("BTC", "binance", 1.0, 100.0, double.NaN, 101.0, 1)]
    [InlineData("BTC", "binance", 1.0, 100.0, 102.0, 99.0, 1)]
    [InlineData("BTC", "binance", 1.0, 100.0, 102.0, 103.0, 1)]
    [InlineData("BTC", "binance", 1.0, 100.0, 102.0, double.NaN, 1)]
    [InlineData("BTC", "binance", 1.0, 100.0, 102.0, 101.0, 0)]
    public async Task A_traded_second_that_cannot_be_read_records_nothing(string underlying, string venue, double volume, double low, double high, double weighted, int count)
    {
        var market = new RecordedMarket();

        (await new RecordMarket(market).RecordTradedSecondAsync(underlying, venue, Morning, volume, low, high, weighted, count, TestContext.Current.CancellationToken)).ShouldBe(0);

        market.TradedSeconds.ShouldBeEmpty();
    }

    [Fact]
    public void A_second_traded_at_one_price_is_readable()
    {
        RecordedTradedSecond.Of("BTC", "binance", Morning, 1, 100, 100, 100, 1).ShouldBe(new RecordedTradedSecond("BTC", "binance", Morning, 1m, 100m, 100m, 100m, 1));
    }
}
