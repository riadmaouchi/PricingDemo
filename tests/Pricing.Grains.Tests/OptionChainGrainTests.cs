using Pricing.Contracts;
using Pricing.Entities;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class OptionChainGrainTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(10);
    private static readonly UnderlyingPricingParameters InitialParameters = new(0.55, 0.04, 0, Version: 1);

    private static string ListChain(string underlyingSymbol, DateOnly expiryDate)
    {
        ListedChainsForTests.Shared.List(new OptionChain(
            new OptionChainKey(underlyingSymbol, expiryDate),
            [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000)],
            OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, InitialParameters);
        return OptionChainGrainKey.For(underlyingSymbol, expiryDate);
    }

    private static async Task<OptionChainTheoreticalValuesUpdate> NextUpdateMatchingAsync(
        IAsyncEnumerator<OptionChainTheoreticalValuesUpdate> watcher,
        Func<OptionChainTheoreticalValuesUpdate, bool> isExpected)
    {
        using var timeout = new CancellationTokenSource(UpdateTimeout);
        while (await watcher.MoveNextAsync().AsTask().WaitAsync(timeout.Token))
        {
            if (isExpected(watcher.Current))
            {
                return watcher.Current;
            }
        }

        throw new InvalidOperationException("Theoretical values stream ended before the expected update.");
    }

    [Fact]
    public async Task Watcher_receives_theoretical_values_once_the_underlying_spot_is_quoted()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var chainKey = ListChain("WATCHED", expiry);
        await using var watcher = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey)
            .WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var nextUpdate = NextUpdateMatchingAsync(watcher, update => update.SpotPrice == 61_000);

        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("WATCHED").QuoteVenueSpotAsync("binance", 61_000, TestClock.Current.GetUtcNow());

        var update = await nextUpdate;
        update.UnderlyingSymbol.ShouldBe("WATCHED");
        update.ExpiryDate.ShouldBe(expiry);
        update.PricingParametersVersion.ShouldBe(1);
        update.Values.OptionCount.ShouldBe(2);
        update.Values.LineAt(0).Right.ShouldBe(OptionRightCode.Call);
        update.Values.LineAt(0).Delta.ShouldBeInRange(0.0, 1.0);
        update.Values.LineAt(1).Delta.ShouldBeInRange(-1.0, 0.0);
        update.Values.TheoreticalValues.ShouldAllBe(theoreticalValue => theoreticalValue > 0);
    }

    [Fact]
    public async Task Revised_pricing_parameters_reach_the_watched_chain_through_the_underlying()
    {
        var chainKey = ListChain("REVISED", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(60)));
        await using var watcher = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey)
            .WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("REVISED");
        var firstUpdate = NextUpdateMatchingAsync(watcher, update => update.PricingParametersVersion == 1);
        await underlying.QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var initial = await firstUpdate;

        var revisedUpdate = NextUpdateMatchingAsync(watcher, update => update.PricingParametersVersion == 2);
        await underlying.ApplyPricingParametersAsync(new UnderlyingPricingParametersUpdate(0.9, 0.04, 0, Version: 2));
        var revised = await revisedUpdate;

        revised.Values.LineAt(0).TheoreticalValue.ShouldBeGreaterThan(initial.Values.LineAt(0).TheoreticalValue);
        revised.Sequence.ShouldBeGreaterThan(initial.Sequence);
    }

    [Fact]
    public async Task A_chain_followed_later_gets_the_newest_parameters_the_underlying_kept_never_an_older_or_replayed_version()
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("KEPTPARAMS");
        await underlying.ApplyPricingParametersAsync(new UnderlyingPricingParametersUpdate(0.9, 0.04, 0, Version: 3));
        await underlying.ApplyPricingParametersAsync(new UnderlyingPricingParametersUpdate(0.3, 0.04, 0, Version: 2));
        await underlying.ApplyPricingParametersAsync(new UnderlyingPricingParametersUpdate(0.3, 0.04, 0, Version: 3));
        var chainKey = ListChain("KEPTPARAMS", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(50)));
        await using var watcher = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey)
            .WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var kept = NextUpdateMatchingAsync(watcher, update => update.PricingParametersVersion != InitialParameters.Version && update.SpotPrice == 60_000);

        await underlying.QuoteVenueSpotAsync("deribit", 60_000, TestClock.Current.GetUtcNow());

        var update = await kept;
        (update.PricingParametersVersion, update.ModelVolatility).ShouldBe((3, 0.9));
    }

    [Fact]
    public async Task Watching_a_chain_that_is_not_listed_ends_immediately()
    {
        var unlistedChainKey = OptionChainGrainKey.For("UNLISTED", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(10)));

        var updates = await fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(unlistedChainKey)
            .WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .ToListAsync(TestContext.Current.CancellationToken);

        updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_watchers_of_the_same_chain_receive_the_same_revaluation()
    {
        var chainKey = ListChain("SHARED", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(90)));
        var chainGrain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey);
        await using var firstWatcher = chainGrain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        await using var secondWatcher = chainGrain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var firstUpdate = NextUpdateMatchingAsync(firstWatcher, update => update.SpotPrice == 62_000);
        var secondUpdate = NextUpdateMatchingAsync(secondWatcher, update => update.SpotPrice == 62_000);

        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("SHARED").QuoteVenueSpotAsync("binance", 62_000, TestClock.Current.GetUtcNow());

        (await firstUpdate).Values.TheoreticalValues.ShouldBe((await secondUpdate).Values.TheoreticalValues);
    }

    [Fact]
    public async Task A_burst_of_spot_quotes_is_revalued_once_at_the_revaluation_rate()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var chainKey = ListChain("BURST", expiry);
        var chainGrain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey);
        await using var watcher = chainGrain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var firstUpdate = NextUpdateMatchingAsync(watcher, update => update.SpotPrice == 60_000);
        await chainGrain.QuoteSpotAsync(60_000, TestClock.Current.GetUtcNow());
        var initial = await firstUpdate;

        for (var tick = 1; tick <= 100; tick++)
        {
            await chainGrain.QuoteSpotAsync(60_000 + tick, TestClock.Current.GetUtcNow());
        }

        var conflated = await NextUpdateMatchingAsync(watcher, update => update.SpotPrice >= 60_090);
        (conflated.Sequence - initial.Sequence).ShouldBeLessThan(20);
    }

    [Fact]
    public async Task Two_active_feeders_sending_the_same_venue_ticks_give_the_spot_of_a_single_feeder()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var chainKey = ListChain("TWOFEEDERS", expiry);
        await using var watcher = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey)
            .WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("TWOFEEDERS");
        var quotedAt = TestClock.Current.GetUtcNow();
        (string Venue, double Price, DateTimeOffset QuotedAt)[] venueTicks =
        [
            ("binance", 60_000, quotedAt), ("coinbase", 60_100, quotedAt.AddMilliseconds(1)), ("kraken", 59_950, quotedAt.AddMilliseconds(2)),
        ];
        var medianOfOneFeeder = NextUpdateMatchingAsync(watcher, update => update.SpotPrice == 60_000);

        await Task.WhenAll(
            Task.Run(async () =>
            {
                foreach (var tick in venueTicks)
                {
                    await underlying.QuoteVenueSpotAsync(tick.Venue, tick.Price, tick.QuotedAt);
                }
            }, TestContext.Current.CancellationToken),
            Task.Run(async () =>
            {
                foreach (var tick in venueTicks.Reverse())
                {
                    await underlying.QuoteVenueSpotAsync(tick.Venue, tick.Price, tick.QuotedAt);
                }
            }, TestContext.Current.CancellationToken));

        (await medianOfOneFeeder).SpotQuotedAt.ShouldBe(quotedAt.AddMilliseconds(2));

        var afterNewerBinanceTick = NextUpdateMatchingAsync(watcher, update => update.SpotPrice == 60_100);
        await underlying.QuoteVenueSpotAsync("binance", 60_200, quotedAt.AddMilliseconds(3));
        await underlying.QuoteVenueSpotAsync("binance", 59_000, quotedAt);

        (await afterNewerBinanceTick).SpotPrice.ShouldBe(60_100);
    }

    [Fact]
    public async Task Option_quotes_from_two_active_feeders_keep_the_newest_quote_of_each_option()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var chainKey = ListChain("TWOQUOTERS", expiry);
        await using var watcher = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey)
            .WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("TWOQUOTERS");
        var quotedAt = TestClock.Current.GetUtcNow();
        await underlying.QuoteVenueSpotAsync("binance", 60_000, quotedAt);
        OptionChainMarketQuotes CallQuotedAt(double bid, DateTimeOffset at) =>
            new("deribit", at, [new OptionMarketQuoteLine(60_000, OptionRightCode.Call, bid, bid + 40, 0.5, 10, 10, at, "TWOQUOTERS-CALL-60000")]);
        var newestQuote = NextUpdateMatchingAsync(watcher, update => update.Values.LineAt(0).BidPrice == 3_610);

        await underlying.QuoteOptionChainMarketAsync(expiry, CallQuotedAt(3_600, quotedAt));
        await underlying.QuoteOptionChainMarketAsync(expiry, CallQuotedAt(3_610, quotedAt.AddMilliseconds(20)));
        await underlying.QuoteOptionChainMarketAsync(expiry, CallQuotedAt(3_605, quotedAt.AddMilliseconds(10)));
        await underlying.QuoteOptionChainMarketAsync(expiry, CallQuotedAt(3_600, quotedAt));

        (await newestQuote).Values.LineAt(0).BidPrice.ShouldBe(3_610);
        var later = await NextUpdateMatchingAsync(watcher, update => update.Sequence > 0);
        later.Values.LineAt(0).BidPrice.ShouldBe(3_610);
    }

    [Fact]
    public async Task An_unreachable_referential_reaches_the_watcher_as_a_readable_error_across_silos()
    {
        var chainKey = OptionChainGrainKey.For(ListedChainsForTests.UnreachableUnderlying, DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30)));
        await using var watcher = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey)
            .WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);

        var error = await Should.ThrowAsync<ReferenceDataUnavailableException>(async () => await watcher.MoveNextAsync());

        error.Message.ShouldContain("unavailable");
    }

    [Fact]
    public async Task The_underlying_describes_the_spot_and_option_quotes_each_venue_sent_it()
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("VENUEHEALTH");
        var now = TestClock.Current.GetUtcNow();
        await underlying.QuoteVenueSpotAsync("okx", 60_010, now);
        await underlying.QuoteOptionChainMarketAsync(new DateOnly(2026, 12, 25), new OptionChainMarketQuotes("okx", now, [new OptionMarketQuoteLine(60_000, OptionRightCode.Call, 2_900, 2_950, 0.5, 1, 1, now, "BTC-USD-261225-60000-C")]));
        await underlying.QuoteVenueSpotAsync("kraken", 60_020, now.AddMinutes(-5));

        var venues = await underlying.DescribeVenuesAsync();

        venues.Select(venue => (venue.Venue, venue.IsSpotFresh, venue.AreOptionsFresh, venue.QuotedExpiries)).ShouldBe([("kraken", false, false, 0), ("okx", true, true, 1)]);
        venues[1].SpotPrice.ShouldBe(60_010);
    }

    [Fact]
    public async Task A_relisted_chain_values_its_new_strikes_and_keeps_its_spot_parameters_market_and_desk_marks()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var chainKey = new OptionChainKey("RELISTED", expiry);
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000);
        var put = new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000);
        ListedChainsForTests.Shared.List(new OptionChain(chainKey, [call, put], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("RELISTED", InitialParameters);
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For("RELISTED", expiry));
        await using var watcher = chain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var quotedAt = TestClock.Current.GetUtcNow();
        var marked = NextUpdateMatchingAsync(watcher, update => update.DeskMarksVersion == 7 && update.PricingParametersVersion == 2 && BidOf(update, call.OptionId) == 3_600);

        await chain.QuoteSpotAsync(60_000, quotedAt);
        await chain.ApplyPricingParametersAsync(new UnderlyingPricingParametersUpdate(0.7, 0.05, 0, Version: 2));
        await chain.QuoteMarketAsync(new OptionChainMarketQuotes("deribit", quotedAt, [new OptionMarketQuoteLine(60_000, OptionRightCode.Call, 3_600, 3_640, 0.5, 10, 10, quotedAt, "RELISTED-CALL-60000")]));
        await chain.ApplyDeskVolatilityMarksAsync(1, 0, 7);
        await marked;
        var newStrike = new ListedOption(Guid.NewGuid(), OptionRight.Call, 65_000);
        ListedChainsForTests.Shared.List(new OptionChain(chainKey, [call, put, newStrike], OptionChain.DefaultExpiryCutoff));
        var relisted = NextUpdateMatchingAsync(watcher, update => update.Values.OptionCount == 3);

        await chain.RefreshListedChainAsync();

        var update = await relisted;
        update.SpotPrice.ShouldBe(60_000);
        update.PricingParametersVersion.ShouldBe(2);
        update.DeskMarksVersion.ShouldBe(7);
        BidOf(update, call.OptionId).ShouldBe(3_600);
        update.Values.TheoreticalValues[update.Values.IndexOf(newStrike.OptionId)].ShouldBeGreaterThan(0);
        (await chain.DescribePricingInputsAsync())!.ParametersVolatility.ShouldBe(0.7);
    }

    [Fact]
    public async Task A_watched_chain_tells_its_edges_and_its_crossed_markets_with_their_venues()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var ticks = new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false);
        var (cheap, crossed) = (new ListedOption(Guid.NewGuid(), OptionRight.Call, 65_000, ticks), new ListedOption(Guid.NewGuid(), OptionRight.Put, 55_000, ticks, [new VenueTradingTerms("okx", "BTC", 0.01m), new VenueTradingTerms("bybit", "USDT", 0.1m)]));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey("OPPORTUNE", expiry), [cheap, crossed], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("OPPORTUNE", InitialParameters);
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For("OPPORTUNE", expiry));
        var unwatched = await chain.DescribeOpportunitiesAsync(2);
        await using var watcher = chain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var quotedAt = TestClock.Current.GetUtcNow();
        var quoted = NextUpdateMatchingAsync(watcher, update => update.SpotPrice == 60_000 && BidOf(update, cheap.OptionId) == 10 && BidOf(update, crossed.OptionId) == 900);

        await chain.QuoteSpotAsync(60_000, quotedAt);
        await chain.QuoteMarketAsync(new OptionChainMarketQuotes("okx", quotedAt, [new OptionMarketQuoteLine(55_000, OptionRightCode.Put, 700, 800, 0.5, 4, 4, quotedAt, "OPPORTUNE-PUT-55000")]));
        await chain.QuoteMarketAsync(new OptionChainMarketQuotes(
            "bybit",
            quotedAt,
            [
                new OptionMarketQuoteLine(65_000, OptionRightCode.Call, 10, 20, 0.5, 2, 3, quotedAt, "OPPORTUNE-CALL-65000"),
                new OptionMarketQuoteLine(55_000, OptionRightCode.Put, 900, 1_000, 0.5, 2, 2, quotedAt, "OPPORTUNE-PUT-55000"),
            ]));
        await quoted;
        var opportunities = await chain.DescribeOpportunitiesAsync(2);
        var routing = (await chain.DescribeRouteAsync(crossed.OptionId, isToBuy: true, 5m)).ShouldNotBeNull();

        (await chain.DescribeRouteAsync(Guid.NewGuid(), isToBuy: true, 5m)).ShouldBeNull();
        (routing.BestSingleVenue, routing.SavedInDollars).ShouldBe((null, null));
        (await chain.DescribeRouteAsync(crossed.OptionId, isToBuy: true, 1m)).ShouldNotBeNull().SavedInDollars.ShouldBe(0);
        (routing.Route.Quantity, routing.Route.QuantityWithoutVenue, routing.Route.AveragePrice, routing.Route.FeesInDollars, routing.Route.CostInDollars).ShouldBe((5m, 0m, 840, 90, 4_290));
        routing.Route.Shares.Select(share => (share.Venue, share.Quantity, share.Price, share.FeesInDollars, string.Join(",", share.PremiumCurrencies))).ShouldBe([("okx", 4m, 800, 72, "BTC"), ("bybit", 1m, 1_000, 18, "USDT")]);
        (unwatched.Edges.Length, unwatched.CrossedMarkets.Length).ShouldBe((0, 0));
        var edge = opportunities.Edges.ShouldHaveSingleItem();
        (edge.OptionId, edge.Strike, edge.Right, edge.IsToBuy, edge.Price, edge.Amount).ShouldBe((cheap.OptionId, 65_000, OptionRightCode.Call, true, 20, 3));
        edge.EdgeInDollars.ShouldBe(edge.FairValue - 20, 1e-9);
        edge.EdgeInTicks.ShouldBe(edge.EdgeInDollars / 5, 1e-9);
        opportunities.CrossedMarkets.ShouldBe([new CrossedMarketReading(crossed.OptionId, 55_000, OptionRightCode.Put, "okx", 800, "bybit", 900, 2, 36, 64)]);
    }

    [Fact]
    public async Task A_chain_activated_after_the_desk_marked_its_expiry_is_valued_with_those_marks()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var chainKey = ListChain("MARKEDFIRST", expiry);
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKEDFIRST");
        await marks.ChangeAsync(expiry, 2, -1, 0, "alice");
        var markedVersion = (await marks.DescribeAsync(expiry)).Version;
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey);
        await using var watcher = chain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var valued = NextUpdateMatchingAsync(watcher, update => update.SpotPrice == 60_000);

        await chain.QuoteSpotAsync(60_000, TestClock.Current.GetUtcNow());

        markedVersion.ShouldBeGreaterThan(0);
        (await valued).DeskMarksVersion.ShouldBe(markedVersion);
    }

    [Fact]
    public async Task A_chain_whose_last_watcher_left_lets_go_of_its_state_and_starts_again_from_the_listing()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(ListChain("LEFTALONE", expiry));
        var firstWatcher = chain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var secondWatcher = chain.WatchTheoreticalValuesAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        var revised = NextUpdateMatchingAsync(firstWatcher, update => update.PricingParametersVersion == 2);
        var revisedForTheSecond = NextUpdateMatchingAsync(secondWatcher, update => update.PricingParametersVersion == 2);
        await chain.QuoteSpotAsync(60_000, TestClock.Current.GetUtcNow());
        await chain.ApplyPricingParametersAsync(new UnderlyingPricingParametersUpdate(0.7, 0.05, 0, Version: 2));
        await revised;
        await revisedForTheSecond;

        await firstWatcher.DisposeAsync();
        (await chain.DescribePricingInputsAsync())!.ParametersVersion.ShouldBe(2);
        await secondWatcher.DisposeAsync();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (await chain.DescribePricingInputsAsync() is { ParametersVersion: 2 })
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    private static double BidOf(OptionChainTheoreticalValuesUpdate update, Guid optionId) =>
        update.Values.BidPrices[update.Values.IndexOf(optionId)];
}
