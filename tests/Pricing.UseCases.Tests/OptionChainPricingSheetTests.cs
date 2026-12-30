using Pricing.Entities;

namespace Pricing.UseCases.Tests;

public sealed class OptionChainPricingSheetTests
{
    private static readonly OptionChainKey ChristmasChain = new("BTC", new DateOnly(2026, 12, 25));
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly UnderlyingPricingParameters CalibratedParameters = new(0.55, 0.04, 0, Version: 3);
    private static readonly TimeSpan StalenessThreshold = TimeSpan.FromSeconds(5);

    private static OptionChainPricingSheet SheetWithOneCallAndOnePut(UnderlyingPricingParameters? parameters = null) =>
        new(
            new OptionChain(
                ChristmasChain,
                [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000)],
                OptionChain.DefaultExpiryCutoff),
            parameters,
            StalenessThreshold);

    [Fact]
    public void No_valuation_is_exposed_before_the_first_revaluation() =>
        SheetWithOneCallAndOnePut(CalibratedParameters).LatestValuations.IsEmpty.ShouldBeTrue();

    [Fact]
    public void Chain_cannot_be_valued_before_a_spot_is_quoted()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.CanBeValued.ShouldBeFalse();
        sheet.Revalue(Now).ShouldBeNull();
    }

    [Fact]
    public void Chain_cannot_be_valued_without_pricing_parameters()
    {
        var sheet = SheetWithOneCallAndOnePut();
        sheet.QuoteSpot(new SpotQuote(60_000, Now));

        sheet.CanBeValued.ShouldBeFalse();
        sheet.Revalue(Now).ShouldBeNull();
    }

    [Fact]
    public void Revaluation_values_every_listed_option_with_the_latest_spot_and_parameters()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(61_000, Now));

        var theoreticalValues = sheet.Revalue(Now).ShouldNotBeNull();

        sheet.LatestValuations.Length.ShouldBe(2);
        theoreticalValues.Spot.Price.ShouldBe(61_000);
        theoreticalValues.PricingParametersVersion.ShouldBe(3);
        var yearsToExpiry = YearFraction.Actual365Fixed(Now, sheet.Chain.ExpiresAt);
        var expectedCall = BlackScholesModel.Value(new UnderlyingMarket(61_000, 0.55, 0.04, 0), OptionRight.Call, 60_000, yearsToExpiry);
        sheet.LatestValuations[0].ShouldBe(expectedCall);
        sheet.LatestValuations[1].Delta.ShouldBeLessThan(0);
    }

    [Fact]
    public void Each_revaluation_increments_the_sequence()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));

        var first = sheet.Revalue(Now).ShouldNotBeNull();
        var second = sheet.Revalue(Now.AddSeconds(1)).ShouldNotBeNull();

        second.Sequence.ShouldBe(first.Sequence + 1);
        sheet.LatestTheoreticalValues.ShouldBeSameAs(second);
    }

    [Fact]
    public void Spot_older_than_the_staleness_threshold_is_flagged_stale()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));

        sheet.Revalue(Now + StalenessThreshold).ShouldNotBeNull().IsSpotStale.ShouldBeFalse();
        sheet.Revalue(Now + StalenessThreshold + TimeSpan.FromMilliseconds(1)).ShouldNotBeNull().IsSpotStale.ShouldBeTrue();
    }

    [Fact]
    public void Out_of_order_spot_quote_is_ignored()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));

        sheet.QuoteSpot(new SpotQuote(10, Now.AddSeconds(-1)));

        sheet.LatestSpot.ShouldBe(new SpotQuote(60_000, Now));
    }

    [Fact]
    public void Older_pricing_parameters_version_is_ignored()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.ApplyPricingParameters(CalibratedParameters with { Volatility = 0.9, Version = 2 });
        sheet.ApplyPricingParameters(CalibratedParameters with { Volatility = 0.9, Version = 3 });

        sheet.PricingParameters.ShouldBe(CalibratedParameters);
    }

    [Fact]
    public void Newer_pricing_parameters_version_replaces_the_current_one()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        var revised = CalibratedParameters with { Volatility = 0.6, Version = 4 };

        sheet.ApplyPricingParameters(revised);

        sheet.PricingParameters.ShouldBe(revised);
    }

    [Fact]
    public void Chain_valued_after_its_expiry_cutoff_is_flagged_expired()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        var afterExpiry = sheet.Chain.ExpiresAt.AddMinutes(1);
        sheet.QuoteSpot(new SpotQuote(60_000, afterExpiry));

        sheet.Revalue(afterExpiry).ShouldNotBeNull().IsExpired.ShouldBeTrue();
    }

    [Fact]
    public async Task Opening_a_sheet_for_an_unlisted_chain_gives_nothing()
    {
        var open = new OpenOptionChainPricingSheet(new ListedOptionChainCatalogStub(null), new PricingParametersCatalogStub(CalibratedParameters));

        (await open.ExecuteAsync(ChristmasChain, StalenessThreshold, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Opening_a_sheet_loads_the_listed_chain_and_its_current_parameters()
    {
        var chain = new OptionChain(ChristmasChain, [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000)], OptionChain.DefaultExpiryCutoff);
        var open = new OpenOptionChainPricingSheet(new ListedOptionChainCatalogStub(chain), new PricingParametersCatalogStub(CalibratedParameters));

        var sheet = (await open.ExecuteAsync(ChristmasChain, StalenessThreshold, TestContext.Current.CancellationToken)).ShouldNotBeNull();

        sheet.Chain.ShouldBeSameAs(chain);
        sheet.PricingParameters.ShouldBe(CalibratedParameters);
    }

    private sealed class ListedOptionChainCatalogStub(OptionChain? chain) : IListedOptionChainCatalog
    {
        public Task<OptionChain?> FindListedChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken) => Task.FromResult(chain);
    }

    private sealed class PricingParametersCatalogStub(UnderlyingPricingParameters? parameters) : IUnderlyingPricingParametersCatalog
    {
        public Task<UnderlyingPricingParameters?> FindCurrentAsync(string underlyingSymbol, CancellationToken cancellationToken) => Task.FromResult(parameters);
    }

    [Fact]
    public void The_market_of_an_option_is_the_best_bid_and_the_best_ask_across_venues()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(2_400, 2_500, 0.55))]);
        sheet.QuoteMarket("okx", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(2_420, 2_510, double.NaN))]);

        sheet.LatestMarketQuotes[0].ShouldBe(new OptionMarketQuote(2_420, 2_500, 0.55));
        sheet.LatestMarketQuotes[1].IsQuoted.ShouldBeFalse();
    }

    [Fact]
    public void A_venue_quoting_again_replaces_what_it_quoted_before()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(2_400, 2_500, 0.55))]);

        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Put, new OptionMarketQuote(1_900, 2_000, 0.56))]);

        sheet.LatestMarketQuotes[0].IsQuoted.ShouldBeFalse();
        sheet.LatestMarketQuotes[1].BidPrice.ShouldBe(1_900);
    }

    [Fact]
    public void A_venue_snapshot_arriving_after_a_newer_one_is_ignored()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        var newer = sheet.QuoteMarket("deribit", Now.AddMilliseconds(20), [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(2_410, 2_450, 0.55))]);

        var older = sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(2_400, 2_440, 0.55))]);
        var sameInstant = sheet.QuoteMarket("deribit", Now.AddMilliseconds(20), [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(2_415, 2_450, 0.55))]);

        (newer, older, sameInstant).ShouldBe((true, false, true));
        sheet.LatestMarketQuotes[0].BidPrice.ShouldBe(2_415);
        sheet.VenueQuotedAt("deribit").ShouldBe(Now.AddMilliseconds(20));
        sheet.VenueQuotedAt("okx").ShouldBe(DateTimeOffset.MinValue);
    }

    [Fact]
    public void Quotes_on_strikes_the_chain_does_not_list_are_ignored()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(65_000, OptionRight.Call, new OptionMarketQuote(900, 1_000, 0.5))]);

        sheet.IsQuotedByTheMarket.ShouldBeFalse();
    }

    [Fact]
    public void Revaluation_implies_the_volatility_of_the_market_next_to_the_theoretical_value()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.Revalue(Now);
        var callAtModelVolatility = sheet.LatestValuations[0].TheoreticalValue;
        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(callAtModelVolatility - 50, callAtModelVolatility + 50, 0.55))]);

        sheet.Revalue(Now);

        var implied = sheet.LatestImpliedVolatilities[0];
        implied.Bid.ShouldBeLessThan(CalibratedParameters.Volatility);
        implied.Ask.ShouldBeGreaterThan(CalibratedParameters.Volatility);
        implied.Mid.ShouldBe(CalibratedParameters.Volatility, 1e-6);
        double.IsNaN(sheet.LatestImpliedVolatilities[1].Mid).ShouldBeTrue();
    }

    [Fact]
    public void Revaluation_gives_the_tick_of_each_option_in_dollars_at_its_market_price_and_keeps_it_while_the_spot_barely_moves()
    {
        var sheet = new OptionChainPricingSheet(
            new OptionChain(
                ChristmasChain,
                [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(0.0001, [new PremiumTickStep(0.005, 0.0005)], IsQuotedInUnderlying: true)),
                 new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000)],
                OptionChain.DefaultExpiryCutoff),
            CalibratedParameters,
            StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(3_600, 3_660, 0.49))]);

        sheet.Revalue(Now);

        sheet.LatestTickSizes[0].ShouldBe(30, 1e-9);
        double.IsNaN(sheet.LatestTickSizes[1]).ShouldBeTrue();

        sheet.QuoteSpot(new SpotQuote(60_120, Now.AddSeconds(1)));
        sheet.Revalue(Now.AddSeconds(1));
        sheet.LatestTickSizes[0].ShouldBe(30, 1e-9);
    }

    [Fact]
    public void A_market_quoting_a_smile_values_every_strike_at_its_own_volatility_inside_the_spread()
    {
        double[] strikes = [40_000, 45_000, 50_000, 55_000, 60_000, 65_000, 70_000, 80_000, 100_000];
        var listed = strikes.SelectMany(strike => new[]
        {
            new ListedOption(Guid.NewGuid(), OptionRight.Call, strike),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, strike),
        }).ToArray();
        var sheet = new OptionChainPricingSheet(new OptionChain(ChristmasChain, listed, OptionChain.DefaultExpiryCutoff), CalibratedParameters, StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        var expiresAt = new DateTimeOffset(ChristmasChain.ExpiryDate.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero);
        var years = (expiresAt - Now).TotalDays / 365;
        var market = new UnderlyingMarket(60_000, 0.55, 0.04, 0);
        var forward = 60_000 * Math.Exp(0.04 * years);
        var quotedSmile = new VolatilitySmile(0.012, 0.12, -0.3, 0.02, 0.15, forward, years, 0);
        double SmileVolatility(double strike) => quotedSmile.VolatilityAt(strike);
        sheet.QuoteMarket("deribit", Now, [.. listed.Select(option =>
        {
            var fair = BlackScholesModel.Value(market with { Volatility = SmileVolatility(option.Strike) }, option.Right, option.Strike, years).TheoreticalValue;
            var halfSpread = Math.Max(fair * 0.01, 5);
            return new VenueOptionQuote(option.Strike, option.Right, new OptionMarketQuote(fair - halfSpread, fair + halfSpread, double.NaN));
        })]);

        sheet.Revalue(Now);

        sheet.LatestSmile.ShouldNotBeNull();
        sheet.LatestSmileObservations.Length.ShouldBeGreaterThan(SmileCalibration.MinimumObservations);
        sheet.LatestSmileSpreads.Length.ShouldBe(sheet.LatestSmileObservations.Length);
        for (var index = 0; index < sheet.LatestSmileSpreads.Length; index++)
        {
            sheet.LatestSmileObservations[index].Volatility.ShouldBeInRange(sheet.LatestSmileSpreads[index].Bid, sheet.LatestSmileSpreads[index].Ask);
        }

        sheet.LatestModelVolatilities[0].ShouldBe(SmileVolatility(40_000), 0.01);
        sheet.LatestModelVolatilities[8].ShouldBe(SmileVolatility(60_000), 0.01);
        for (var index = 0; index < listed.Length; index++)
        {
            var quote = sheet.LatestMarketQuotes[index];
            sheet.LatestValuations[index].TheoreticalValue.ShouldBeInRange(quote.BidPrice, quote.AskPrice);
        }
    }

    [Fact]
    public void Without_enough_quoted_strikes_the_chain_keeps_its_calibrated_volatility()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(3_600, 3_660, 0.49))]);

        sheet.Revalue(Now);

        sheet.LatestSmile.ShouldBeNull();
        sheet.LatestSmileObservations.IsEmpty.ShouldBeTrue();
        sheet.LatestSmileSpreads.IsEmpty.ShouldBeTrue();
        sheet.LatestModelVolatilities.ToArray().ShouldBe([0.55, 0.55]);
    }

    [Fact]
    public void A_quote_far_from_the_smile_its_neighbours_draw_stands_out_of_the_market()
    {
        double[] strikes = [.. Enumerable.Range(0, 21).Select(index => 50_000 + (index * 1_000.0))];
        var listed = strikes.SelectMany(strike => new[]
        {
            new ListedOption(Guid.NewGuid(), OptionRight.Call, strike),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, strike),
        }).ToArray();
        var sheet = new OptionChainPricingSheet(new OptionChain(ChristmasChain, listed, OptionChain.DefaultExpiryCutoff), CalibratedParameters, StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        var expiresAt = new DateTimeOffset(ChristmasChain.ExpiryDate.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero);
        var years = (expiresAt - Now).TotalDays / 365;
        var market = new UnderlyingMarket(60_000, 0.55, 0.04, 0);
        var forward = 60_000 * Math.Exp(0.04 * years);
        var quotedSmile = new VolatilitySmile(0.012, 0.12, -0.3, 0.02, 0.15, forward, years, 0);
        sheet.QuoteMarket("deribit", Now, [.. listed.Select(option =>
        {
            var isOutlier = option.Strike == 64_000 && option.Right == OptionRight.Call;
            var volatility = quotedSmile.VolatilityAt(option.Strike) + (isOutlier ? 0.04 : 0);
            var fair = BlackScholesModel.Value(market with { Volatility = volatility }, option.Right, option.Strike, years).TheoreticalValue;
            var halfSpread = Math.Max(fair * 0.005, 5);
            return new VenueOptionQuote(option.Strike, option.Right, new OptionMarketQuote(fair - halfSpread, fair + halfSpread, double.NaN));
        })]);

        sheet.Revalue(Now);

        var outlier = Array.FindIndex(listed, option => option.Strike == 64_000 && option.Right == OptionRight.Call);
        sheet.LatestValuations[outlier].TheoreticalValue.ShouldBeLessThan(sheet.LatestMarketQuotes[outlier].BidPrice);
        var neighbour = Array.FindIndex(listed, option => option.Strike == 66_000 && option.Right == OptionRight.Call);
        sheet.LatestValuations[neighbour].TheoreticalValue.ShouldBeInRange(sheet.LatestMarketQuotes[neighbour].BidPrice, sheet.LatestMarketQuotes[neighbour].AskPrice);
    }

    [Fact]
    public void The_forward_comes_from_the_market_when_calls_and_puts_are_quoted_together()
    {
        double[] strikes = [55_000, 58_000, 60_000, 62_000, 65_000];
        var listed = strikes.SelectMany(strike => new[]
        {
            new ListedOption(Guid.NewGuid(), OptionRight.Call, strike),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, strike),
        }).ToArray();
        var sheet = new OptionChainPricingSheet(new OptionChain(ChristmasChain, listed, OptionChain.DefaultExpiryCutoff), CalibratedParameters, StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        var expiresAt = new DateTimeOffset(ChristmasChain.ExpiryDate.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero);
        var years = (expiresAt - Now).TotalDays / 365;
        var venueMarket = new UnderlyingMarket(60_000, 0.5, 0.09, 0.01);
        sheet.QuoteMarket("deribit", Now, [.. listed.Select(option =>
        {
            var fair = BlackScholesModel.Value(venueMarket, option.Right, option.Strike, years).TheoreticalValue;
            return new VenueOptionQuote(option.Strike, option.Right, new OptionMarketQuote(fair - 5, fair + 5, double.NaN));
        })]);

        sheet.Revalue(Now);

        sheet.LatestForward.ShouldBe(60_000 * Math.Exp(0.08 * years), 0.5);
        sheet.LatestCarry.ShouldNotBeNull().PairedStrikes.ShouldBe(5);
        sheet.LatestImpliedVolatilities[4].Mid.ShouldBe(0.5, 1e-3);
    }

    [Fact]
    public void Before_any_market_quote_every_option_is_unquoted_with_unknown_implied_volatilities()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.LatestMarketQuotes.ToArray().ShouldAllBe(quote => !quote.IsQuoted && double.IsNaN(quote.BidPrice));
        sheet.LatestImpliedVolatilities.ToArray().ShouldAllBe(implied => implied == OptionImpliedVolatilities.Unknown);
    }

    [Fact]
    public void A_spot_quoted_at_the_same_instant_replaces_the_previous_one()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));

        sheet.QuoteSpot(new SpotQuote(60_100, Now));

        sheet.LatestSpot.ShouldBe(new SpotQuote(60_100, Now));
    }

    private static VenueOptionQuote CallQuotedAt(double bid, double ask, int venue, double markVolatility = double.NaN) =>
        new(60_000, OptionRight.Call, new OptionMarketQuote(bid, ask, markVolatility, 1, 1, venue, venue));

    [Fact]
    public void A_market_crossed_between_venues_is_shown_as_it_is_but_priced_on_the_tightest_venue()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));

        sheet.QuoteMarket("bybit", Now, [CallQuotedAt(4_900, 5_000, 2)]);
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(4_700, 4_850, 3, markVolatility: 0.52)]);
        sheet.QuoteMarket("deribit", Now, [CallQuotedAt(4_600, 4_950, 0)]);

        var shown = sheet.LatestMarketQuotes[0];
        (shown.BidPrice, shown.BidVenue, shown.AskPrice, shown.AskVenue).ShouldBe((4_900, 2, 4_850, 3));
        var priced = sheet.LatestPricingMarketQuotes[0];
        (priced.BidPrice, priced.AskPrice, priced.BidVenue, priced.AskVenue).ShouldBe((4_900, 5_000, 2, 2));
        priced.MarkImpliedVolatility.ShouldBe(0.52);
        sheet.Revalue(Now).ShouldNotBeNull();
        var implied = sheet.LatestImpliedVolatilities[0];
        implied.Bid.ShouldBeLessThan(implied.Ask);
    }

    [Fact]
    public void A_market_crossed_by_venues_quoting_one_side_each_is_priced_without_sides()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.QuoteMarket("bybit", Now, [CallQuotedAt(4_900, double.NaN, 2, markVolatility: 0.5)]);
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(double.NaN, 4_850, 3)]);

        sheet.LatestMarketQuotes[0].IsCrossed.ShouldBeTrue();
        var priced = sheet.LatestPricingMarketQuotes[0];
        double.IsNaN(priced.BidPrice).ShouldBeTrue();
        double.IsNaN(priced.AskPrice).ShouldBeTrue();
        priced.MarkImpliedVolatility.ShouldBe(0.5);
    }

    [Fact]
    public void An_uncrossed_market_is_priced_as_shown()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.QuoteMarket("bybit", Now, [CallQuotedAt(4_800, 4_950, 2)]);
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(4_850, 5_100, 3)]);

        sheet.LatestPricingMarketQuotes[0].ShouldBe(sheet.LatestMarketQuotes[0]);
        (sheet.LatestMarketQuotes[0].BidPrice, sheet.LatestMarketQuotes[0].BidVenue, sheet.LatestMarketQuotes[0].AskPrice, sheet.LatestMarketQuotes[0].AskVenue).ShouldBe((4_850, 3, 4_950, 2));
    }

    [Fact]
    public void The_tightest_venue_keeps_its_own_mark_volatility_when_it_quotes_one()
    {
        var merged = new OptionMarketQuote(4_900, 4_850, 0.6, 1, 1, 2, 3);
        var tightest = new OptionMarketQuote(4_700, 4_850, 0.52, 1, 1, 3, 3);

        OptionChainPricingSheet.UncrossedForPricing(merged, tightest).MarkImpliedVolatility.ShouldBe(0.52);
        OptionChainPricingSheet.UncrossedForPricing(merged, tightest with { MarkImpliedVolatility = double.NaN }).MarkImpliedVolatility.ShouldBe(0.6);
        OptionChainPricingSheet.UncrossedForPricing(merged, tightest with { MarkImpliedVolatility = 0 }).MarkImpliedVolatility.ShouldBe(0.6);
    }

    [Fact]
    public void A_chain_nobody_quotes_yet_has_no_pricing_market()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.LatestPricingMarketQuotes.ToArray().ShouldAllBe(quote => double.IsNaN(quote.BidPrice) && double.IsNaN(quote.AskPrice) && double.IsNaN(quote.MarkImpliedVolatility));
    }

    [Fact]
    public void The_tightest_venue_is_chosen_again_from_the_quotes_of_now()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteMarket("bybit", Now, [CallQuotedAt(4_900, 5_000, 2)]);
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(4_700, 4_850, 3)]);

        sheet.QuoteMarket("bybit", Now.AddSeconds(1), [CallQuotedAt(4_900, double.NaN, 2)]);
        sheet.QuoteMarket("okx", Now.AddSeconds(1), [CallQuotedAt(double.NaN, 4_850, 3)]);

        sheet.LatestMarketQuotes[0].IsCrossed.ShouldBeTrue();
        double.IsNaN(sheet.LatestPricingMarketQuotes[0].BidPrice).ShouldBeTrue();
    }

    [Fact]
    public void Between_venues_as_tight_as_each_other_the_one_seen_first_prices_the_crossed_market()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);

        sheet.QuoteMarket("bybit", Now, [CallQuotedAt(4_900, 5_000, 2)]);
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(4_700, 4_800, 3)]);
        sheet.QuoteMarket("deribit", Now, [CallQuotedAt(4_500, 4_800, 0)]);

        (sheet.LatestPricingMarketQuotes[0].BidVenue, sheet.LatestPricingMarketQuotes[0].BidPrice).ShouldBe((2, 4_900));
    }

    [Fact]
    public void A_venue_that_stopped_quoting_options_leaves_the_market_after_two_minutes()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now.AddMinutes(3)));
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(4_900, 5_000, 3)]);
        sheet.QuoteMarket("bybit", Now.AddMinutes(1), [CallQuotedAt(4_800, 5_100, 2)]);

        sheet.Revalue(Now.AddMinutes(3)).ShouldNotBeNull();

        (sheet.LatestMarketQuotes[0].BidPrice, sheet.LatestMarketQuotes[0].BidVenue).ShouldBe((4_800, 2));
        sheet.QuotesByVenue.Keys.ShouldBe(["bybit"]);
        sheet.VenueQuotedAt("okx").ShouldBe(DateTimeOffset.MinValue);
    }

    [Fact]
    public void A_venue_quoting_exactly_two_minutes_ago_still_counts_and_a_forgotten_venue_returns_with_its_next_quotes()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(4_900, 5_000, 3)]);

        sheet.ForgetSilentVenues(Now + OptionChainPricingSheet.DefaultVenueQuoteStalenessThreshold).ShouldBeFalse();
        sheet.ForgetSilentVenues(Now.AddMinutes(2).AddTicks(1)).ShouldBeTrue();
        sheet.LatestMarketQuotes[0].IsQuoted.ShouldBeFalse();
        sheet.QuoteMarket("okx", Now.AddMinutes(5), [CallQuotedAt(4_950, 5_050, 3)]).ShouldBeTrue();

        sheet.LatestMarketQuotes[0].BidPrice.ShouldBe(4_950);
    }

    [Fact]
    public void The_staleness_of_venue_quotes_can_be_chosen_per_sheet()
    {
        var sheet = new OptionChainPricingSheet(
            new OptionChain(ChristmasChain, [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000)], OptionChain.DefaultExpiryCutoff),
            CalibratedParameters,
            StalenessThreshold,
            TimeSpan.FromSeconds(30));
        sheet.QuoteMarket("okx", Now, [CallQuotedAt(4_900, 5_000, 3)]);

        sheet.ForgetSilentVenues(Now.AddSeconds(31)).ShouldBeTrue();
    }

    private static OptionChainPricingSheet SheetQuotingASmile(UnderlyingPricingParameters parameters)
    {
        double[] strikes = [40_000, 45_000, 50_000, 55_000, 60_000, 65_000, 70_000, 80_000, 100_000];
        var listed = strikes.SelectMany(strike => new[]
        {
            new ListedOption(Guid.NewGuid(), OptionRight.Call, strike),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, strike),
        }).ToArray();
        var sheet = new OptionChainPricingSheet(new OptionChain(ChristmasChain, listed, OptionChain.DefaultExpiryCutoff), parameters, StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        var expiresAt = new DateTimeOffset(ChristmasChain.ExpiryDate.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero);
        var years = (expiresAt - Now).TotalDays / 365;
        var market = new UnderlyingMarket(60_000, 0.55, 0.06, 0.01);
        var forward = 60_000 * Math.Exp(0.05 * years);
        var quotedSmile = new VolatilitySmile(0.012, 0.12, -0.3, 0.02, 0.15, forward, years, 0);
        sheet.QuoteMarket("deribit", Now, [.. listed.Select(option =>
        {
            var fair = BlackScholesModel.Value(market with { Volatility = quotedSmile.VolatilityAt(option.Strike) }, option.Right, option.Strike, years).TheoreticalValue;
            var halfSpread = Math.Max(fair * 0.01, 5);
            return new VenueOptionQuote(option.Strike, option.Right, new OptionMarketQuote(fair - halfSpread, fair + halfSpread, double.NaN));
        })]);
        sheet.Revalue(Now);
        return sheet;
    }

    [Fact]
    public void A_market_quoting_enough_strikes_supplies_the_volatility_and_the_carry_and_the_sheet_says_so()
    {
        var sheet = SheetQuotingASmile(CalibratedParameters);

        var inputs = sheet.DescribePricingInputs().ShouldNotBeNull();

        inputs.VolatilitySource.ShouldBe(ChainPricingInputs.FromTheSmile);
        inputs.SmileStrikes.ShouldBeGreaterThan(SmileCalibration.MinimumObservations);
        inputs.CarrySource.ShouldBe(ChainPricingInputs.FromPutCallParity);
        inputs.PairedStrikes.ShouldBeGreaterThanOrEqualTo(MarketCarry.MinimumPairedStrikes);
        inputs.RiskFreeRate.ShouldBe(0.06, 0.005);
        inputs.DiscountFactor.ShouldBe(Math.Exp(-inputs.RiskFreeRate * inputs.YearsToExpiry), 1e-12);
        inputs.Forward.ShouldBe(sheet.LatestForward);
        inputs.AtTheMoneyVolatility.ShouldBe(sheet.LatestSmile.ShouldNotBeNull().VolatilityAt(sheet.LatestForward), 1e-12);
        (inputs.Parameters, inputs.SpotPrice).ShouldBe((CalibratedParameters, 60_000.0));
    }

    [Fact]
    public void A_volatility_forced_by_the_desk_values_every_strike_flat_even_when_the_market_quotes_a_smile()
    {
        var sheet = SheetQuotingASmile(CalibratedParameters with { ForcesVolatility = true });

        var inputs = sheet.DescribePricingInputs().ShouldNotBeNull();

        sheet.LatestSmile.ShouldBeNull();
        sheet.LatestModelVolatilities.ToArray().ShouldAllBe(volatility => volatility == 0.55);
        (inputs.VolatilitySource, inputs.SmileStrikes, inputs.AtTheMoneyVolatility).ShouldBe((ChainPricingInputs.ForcedByTheDesk, 0, 0.55));
        inputs.CarrySource.ShouldBe(ChainPricingInputs.FromPutCallParity);
        sheet.LatestImpliedVolatilities[8].Mid.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void A_carry_forced_by_the_desk_keeps_the_rate_and_dividend_of_the_parameters()
    {
        var sheet = SheetQuotingASmile(CalibratedParameters with { ForcesCarry = true });

        var inputs = sheet.DescribePricingInputs().ShouldNotBeNull();

        sheet.LatestCarry.ShouldBeNull();
        (inputs.CarrySource, inputs.PairedStrikes, inputs.RiskFreeRate, inputs.DividendYield).ShouldBe((ChainPricingInputs.ForcedByTheDesk, 0, 0.04, 0.0));
        inputs.VolatilitySource.ShouldBe(ChainPricingInputs.FromTheSmile);
    }

    [Fact]
    public void Without_market_quotes_the_parameters_supply_everything_and_an_unvalued_sheet_describes_nothing()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.DescribePricingInputs().ShouldBeNull();
        sheet.QuoteSpot(new SpotQuote(60_000, Now));

        sheet.Revalue(Now);

        var inputs = sheet.DescribePricingInputs().ShouldNotBeNull();
        (inputs.VolatilitySource, inputs.CarrySource).ShouldBe((ChainPricingInputs.FromTheParameters, ChainPricingInputs.FromTheParameters));
        (inputs.AtTheMoneyVolatility, inputs.RiskFreeRate, inputs.SmileStrikes, inputs.PairedStrikes).ShouldBe((0.55, 0.04, 0, 0));
        inputs.YearsToExpiry.ShouldBe(sheet.LatestYearsToExpiry);
    }

    [Fact]
    public void Without_a_parity_the_carry_comes_from_the_venue_futures_and_a_parity_or_a_forced_carry_wins_over_it()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        var expiresAt = new DateTimeOffset(ChristmasChain.ExpiryDate.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero);
        var years = (expiresAt - Now).TotalDays / 365;
        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(3_600, 3_660, 0.49))], new VenueForwardQuote(60_000 * Math.Exp(0.07 * years), 60_000, true, Now));
        sheet.QuoteMarket("okx", Now, [], new VenueForwardQuote(60_000 * Math.Exp(0.09 * years), 60_000, true, Now));

        sheet.Revalue(Now);

        var inputs = sheet.DescribePricingInputs().ShouldNotBeNull();
        (inputs.CarrySource, inputs.FuturesVenues).ShouldBe((ChainPricingInputs.FromFutures, 2));
        inputs.RiskFreeRate.ShouldBe(0.04, 1e-12);
        inputs.Forward.ShouldBe(60_000 * Math.Exp(0.08 * years), 1e-6);
        sheet.LatestFuturesCarry.ShouldNotBeNull().Carry.ShouldBe(0.08, 1e-9);

        sheet.ApplyPricingParameters(CalibratedParameters with { Version = 4, ForcesCarry = true });
        sheet.Revalue(Now);
        (sheet.DescribePricingInputs()!.CarrySource, sheet.LatestFuturesCarry).ShouldBe((ChainPricingInputs.ForcedByTheDesk, null));
    }

    [Fact]
    public void A_forgotten_venue_takes_its_forward_away()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.QuoteMarket("deribit", Now, [new VenueOptionQuote(60_000, OptionRight.Call, new OptionMarketQuote(3_600, 3_660, 0.49))], new VenueForwardQuote(60_400, 60_000, true, Now));
        sheet.ForwardsByVenue.Count.ShouldBe(1);

        sheet.ForgetSilentVenues(Now.AddMinutes(5)).ShouldBeTrue();
        sheet.QuoteSpot(new SpotQuote(60_000, Now.AddMinutes(5)));
        sheet.Revalue(Now.AddMinutes(5));

        sheet.ForwardsByVenue.ShouldBeEmpty();
        sheet.DescribePricingInputs()!.CarrySource.ShouldBe(ChainPricingInputs.FromTheParameters);
    }

    [Fact]
    public void A_chain_smooths_its_futures_carry_from_one_revaluation_to_the_next()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        var years = (new DateTimeOffset(ChristmasChain.ExpiryDate.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero) - Now).TotalDays / 365;
        sheet.QuoteMarket("deribit", Now, [], new VenueForwardQuote(60_000 * Math.Exp(0.04 * years), 60_000, true, Now));
        sheet.Revalue(Now);
        sheet.LatestFuturesCarry.ShouldNotBeNull().Carry.ShouldBe(0.04, 1e-9);

        var later = Now.AddMinutes(1);
        var laterYears = (new DateTimeOffset(ChristmasChain.ExpiryDate.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero) - later).TotalDays / 365;
        sheet.QuoteSpot(new SpotQuote(60_000, later));
        sheet.QuoteMarket("deribit", later, [], new VenueForwardQuote(60_000 * Math.Exp(0.08 * laterYears), 60_000, true, later));
        sheet.Revalue(later);

        sheet.LatestFuturesCarry.ShouldNotBeNull().Carry.ShouldBe(0.06, 1e-9);
    }

    [Fact]
    public void The_parity_of_enough_quoted_strikes_keeps_priority_over_the_futures()
    {
        var sheet = SheetQuotingASmile(CalibratedParameters);
        sheet.QuoteMarket("bybit", Now, [], new VenueForwardQuote(70_000, 60_000, true, Now));

        sheet.Revalue(Now);

        sheet.DescribePricingInputs()!.CarrySource.ShouldBe(ChainPricingInputs.FromPutCallParity);
        sheet.LatestFuturesCarry.ShouldBeNull();
    }

    [Fact]
    public void Values_an_option_at_its_desk_volatility_plus_a_shift_on_the_last_valuation()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        var call = sheet.Chain.OptionIds[0];
        sheet.ValueWithVolatilityShift(call, 10).ShouldBeNull();
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.Revalue(Now);

        var unshifted = sheet.ValueWithVolatilityShift(call, 0).ShouldNotBeNull();
        var shifted = sheet.ValueWithVolatilityShift(call, 10).ShouldNotBeNull();

        unshifted.ShouldBe(sheet.LatestDeskFairValues[0], 1e-9);
        var exact = BlackScholesModel.Value(ExpirySlice.ForTimeToExpiry(sheet.LatestMarket!.Value with { Volatility = 0.65 }, sheet.LatestYearsToExpiry), OptionRight.Call, 60_000).TheoreticalValue;
        shifted.ShouldBe(exact, 1e-9);
        Math.Abs(shifted - (unshifted + (sheet.LatestValuations[0].Vega * 0.10))).ShouldBeGreaterThan(1e-3);
        sheet.ValueWithVolatilityShift(Guid.NewGuid(), 10).ShouldBeNull();
    }

    [Theory]
    [InlineData(-30, 0)]
    [InlineData(10, 25)]
    public void Values_an_option_after_a_move_of_the_spot_and_of_its_own_volatility(double spotMove, double volatilityMove)
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        var call = sheet.Chain.OptionIds[0];
        sheet.ValueAfterMove(call, spotMove, volatilityMove).ShouldBeNull();
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.Revalue(Now);

        var moved = sheet.LatestMarket!.Value with { Spot = 60_000 * (1 + (spotMove / 100)), Volatility = 0.55 + (volatilityMove / 100) };
        var expected = BlackScholesModel.Value(ExpirySlice.ForTimeToExpiry(moved, sheet.LatestYearsToExpiry), OptionRight.Call, 60_000).TheoreticalValue;

        sheet.ValueAfterMove(call, spotMove, volatilityMove).ShouldNotBeNull().ShouldBe(expected, 1e-9);
        sheet.ValueAfterMove(call, 0, 0).ShouldNotBeNull().ShouldBe(sheet.LatestDeskFairValues[0], 1e-9);
        sheet.ValueAfterMove(Guid.NewGuid(), spotMove, volatilityMove).ShouldBeNull();
    }

    [Fact]
    public void Values_an_option_with_its_greeks_at_a_volatility_chosen_for_it()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        var put = sheet.Chain.OptionIds[1];
        sheet.ValuationAtVolatility(put, 0.8).ShouldBeNull();
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.Revalue(Now);

        var expected = BlackScholesModel.Value(ExpirySlice.ForTimeToExpiry(sheet.LatestMarket!.Value with { Volatility = 0.8 }, sheet.LatestYearsToExpiry), sheet.Chain.Rights[1], sheet.Chain.Strikes[1]);

        sheet.ValuationAtVolatility(put, 0.8).ShouldBe(expected);
        sheet.ValuationAtVolatility(Guid.NewGuid(), 0.8).ShouldBeNull();
    }

    [Fact]
    public void A_shift_far_below_the_desk_volatility_values_at_the_lowest_volatility()
    {
        var sheet = SheetWithOneCallAndOnePut(CalibratedParameters);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.Revalue(Now);

        var floor = BlackScholesModel.Value(ExpirySlice.ForTimeToExpiry(sheet.LatestMarket!.Value with { Volatility = DeskVolatilityMarks.LowestDeskVolatility }, sheet.LatestYearsToExpiry), OptionRight.Call, 60_000).TheoreticalValue;
        sheet.ValueWithVolatilityShift(sheet.Chain.OptionIds[0], -60).ShouldNotBeNull().ShouldBe(floor, 1e-9);
    }

    [Fact]
    public void The_desk_fair_follows_the_newest_valid_marks_and_equals_the_theoretical_value_without_them()
    {
        var sheet = SheetQuotingASmile(CalibratedParameters);
        sheet.LatestDeskFairValues.ToArray().ShouldBe([.. sheet.LatestValuations.ToArray().Select(valuation => valuation.TheoreticalValue)]);

        sheet.ApplyDeskMarks(new DeskVolatilityMarks(2, 0), 3).ShouldBeTrue();
        sheet.ApplyDeskMarks(new DeskVolatilityMarks(5, 0), 2).ShouldBeFalse();
        sheet.ApplyDeskMarks(new DeskVolatilityMarks(50, 0), 4).ShouldBeFalse();
        sheet.Revalue(Now);

        (sheet.DeskMarks, sheet.DeskMarksVersion).ShouldBe((new DeskVolatilityMarks(2, 0), 3L));
        sheet.LatestDeskVolatilities[8].ShouldBe(sheet.LatestModelVolatilities[8] + 0.02, 1e-12);
        sheet.LatestDeskFairValues[8].ShouldBeGreaterThan(sheet.LatestValuations[8].TheoreticalValue);
        SheetWithOneCallAndOnePut(CalibratedParameters).LatestDeskFairValues.IsEmpty.ShouldBeTrue();
    }

    private static readonly string[] Venues = ["deribit", "binance", "bybit", "okx"];
    private static readonly PremiumTickSchedule FiveDollarTicks = new(5, [], IsQuotedInUnderlying: false);

    private static OptionChainPricingSheet SheetAroundTheMoney()
    {
        var sheet = new OptionChainPricingSheet(
            new OptionChain(
                ChristmasChain,
                [
                    .. new double[] { 55_000, 58_000, 62_000, 65_000 }.SelectMany(strike => new[]
                    {
                        new ListedOption(Guid.NewGuid(), OptionRight.Call, strike, FiveDollarTicks),
                        new ListedOption(Guid.NewGuid(), OptionRight.Put, strike, FiveDollarTicks),
                    }),
                ],
                OptionChain.DefaultExpiryCutoff),
            CalibratedParameters with { ForcesVolatility = true, ForcesCarry = true },
            StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.Revalue(Now).ShouldNotBeNull();
        return sheet;
    }

    private static double ValueOf(OptionChainPricingSheet sheet, double strike, OptionRight right) =>
        sheet.LatestValuations[IndexOf(sheet, strike, right)].TheoreticalValue;

    private static int IndexOf(OptionChainPricingSheet sheet, double strike, OptionRight right) =>
        Enumerable.Range(0, sheet.Chain.Count).Single(index => sheet.Chain.Strikes[index].CompareTo(strike) == 0 && sheet.Chain.Rights[index] == right);

    private static VenueOptionQuote Around(OptionChainPricingSheet sheet, double strike, OptionRight right, double bidGap, double askGap, int venue = 0) =>
        new(strike, right, new OptionMarketQuote(ValueOf(sheet, strike, right) + bidGap, ValueOf(sheet, strike, right) + askGap, double.NaN, 2, 3, venue, venue));

    [Fact]
    public void Out_of_the_money_edges_beyond_the_threshold_are_told_the_best_one_first()
    {
        var sheet = SheetAroundTheMoney();
        sheet.QuoteMarket("deribit", Now,
        [
            Around(sheet, 62_000, OptionRight.Call, -40, -20),
            Around(sheet, 65_000, OptionRight.Call, -20, -9),
            Around(sheet, 55_000, OptionRight.Put, 30, 60),
            Around(sheet, 58_000, OptionRight.Call, -400, -300),
            Around(sheet, 62_000, OptionRight.Put, -400, -300),
        ]);
        sheet.Revalue(Now).ShouldNotBeNull();

        var opportunities = sheet.OpportunitiesAt(Now, 2, Venues);

        opportunities.CrossedMarkets.ShouldBeEmpty();
        opportunities.Edges.Select(opportunity => (opportunity.Strike, opportunity.Right, opportunity.Edge.Action, Math.Round(opportunity.Edge.InTicks, 6)))
            .ShouldBe([(55_000, OptionRight.Put, EdgeAction.Sell, 6), (62_000, OptionRight.Call, EdgeAction.Buy, 4)]);
        opportunities.Edges[0].OptionId.ShouldBe(sheet.Chain.OptionIds[IndexOf(sheet, 55_000, OptionRight.Put)]);
        opportunities.Edges[0].FairValue.ShouldBe(ValueOf(sheet, 55_000, OptionRight.Put));
        sheet.OpportunitiesAt(Now, 1, Venues).Edges.Count.ShouldBe(3);
    }

    [Fact]
    public void Edges_are_measured_against_the_desk_fair_price_once_the_desk_marks_the_expiry()
    {
        var sheet = SheetAroundTheMoney();
        sheet.QuoteMarket("deribit", Now, [Around(sheet, 62_000, OptionRight.Call, -10, 10)]);
        sheet.ApplyDeskMarks(new DeskVolatilityMarks(5, 0), 1).ShouldBeTrue();
        sheet.Revalue(Now).ShouldNotBeNull();

        var edge = sheet.OpportunitiesAt(Now, 2, Venues).Edges.ShouldHaveSingleItem();

        edge.FairValue.ShouldBe(sheet.LatestDeskFairValues[IndexOf(sheet, 62_000, OptionRight.Call)]);
        edge.Edge.InDollars.ShouldBe(edge.FairValue - ValueOf(sheet, 62_000, OptionRight.Call) - 10, 1e-6);
    }

    [Fact]
    public void Crossed_markets_are_told_only_when_the_gap_pays_the_fees_of_both_venues()
    {
        var sheet = SheetAroundTheMoney();
        sheet.QuoteMarket("bybit", Now,
        [
            Around(sheet, 55_000, OptionRight.Call, 100, 200, 2), Around(sheet, 62_000, OptionRight.Call, 200, 300, 2), Around(sheet, 65_000, OptionRight.Call, 10, 300, 2),
        ]);
        sheet.QuoteMarket("okx", Now,
        [
            Around(sheet, 55_000, OptionRight.Call, -200, 0, 3), Around(sheet, 62_000, OptionRight.Call, -200, 0, 3), Around(sheet, 65_000, OptionRight.Call, -200, 0, 3),
        ]);
        sheet.Revalue(Now).ShouldNotBeNull();

        var opportunities = sheet.OpportunitiesAt(Now, 2, Venues);

        opportunities.Edges.ShouldBeEmpty();
        opportunities.CrossedMarkets.Select(opportunity => (opportunity.Strike, opportunity.Right, opportunity.Market.BuyVenue, opportunity.Market.SellVenue))
            .ShouldBe([(62_000, OptionRight.Call, 3, 2), (55_000, OptionRight.Call, 3, 2)]);
        opportunities.CrossedMarkets[0].OptionId.ShouldBe(sheet.Chain.OptionIds[IndexOf(sheet, 62_000, OptionRight.Call)]);
        opportunities.CrossedMarkets[0].Market.FeesInDollars.ShouldBe(36, 1e-9);
    }

    [Fact]
    public void The_fee_of_a_crossed_market_is_the_one_of_the_venue_that_quotes_it()
    {
        var sheet = SheetAroundTheMoney();
        sheet.QuoteMarket("bybit", Now, [new VenueOptionQuote(65_000, OptionRight.Call, new OptionMarketQuote(100, 110, double.NaN, 1, 1, 2, 2))]);
        sheet.QuoteMarket("okx", Now, [new VenueOptionQuote(65_000, OptionRight.Call, new OptionMarketQuote(10, 20, double.NaN, 1, 1, 3, 3))]);
        sheet.Revalue(Now).ShouldNotBeNull();

        sheet.OpportunitiesAt(Now, 2, Venues).CrossedMarkets.ShouldHaveSingleItem().Market.FeesInDollars.ShouldBe((20 * 0.07) + (100 * 0.125), 1e-9);
    }

    [Fact]
    public void Nothing_is_told_before_the_first_revaluation_on_a_stale_spot_nor_after_the_expiry()
    {
        var unvalued = SheetWithOneCallAndOnePut(CalibratedParameters);
        unvalued.OpportunitiesAt(Now, 0, Venues).ShouldBeSameAs(ChainOpportunities.None);

        var sheet = SheetAroundTheMoney();
        sheet.QuoteMarket("deribit", Now, [Around(sheet, 62_000, OptionRight.Call, -40, -20)]);
        sheet.Revalue(Now).ShouldNotBeNull();
        sheet.OpportunitiesAt(Now + StalenessThreshold, 2, Venues).Edges.ShouldHaveSingleItem();
        sheet.OpportunitiesAt(Now + StalenessThreshold + TimeSpan.FromTicks(1), 2, Venues).ShouldBeSameAs(ChainOpportunities.None);

        var expiry = sheet.Chain.ExpiresAt;
        sheet.QuoteSpot(new SpotQuote(60_000, expiry));
        sheet.Revalue(expiry).ShouldNotBeNull();
        sheet.OpportunitiesAt(expiry, 0, Venues).ShouldBeSameAs(ChainOpportunities.None);
    }

    [Fact]
    public void No_more_than_five_of_each_kind_are_told()
    {
        double[] strikes = [61_000, 62_000, 63_000, 64_000, 65_000, 66_000];
        var sheet = new OptionChainPricingSheet(
            new OptionChain(ChristmasChain, [.. strikes.Select(strike => new ListedOption(Guid.NewGuid(), OptionRight.Call, strike, FiveDollarTicks))], OptionChain.DefaultExpiryCutoff),
            CalibratedParameters with { ForcesVolatility = true, ForcesCarry = true },
            StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.Revalue(Now).ShouldNotBeNull();
        sheet.QuoteMarket("deribit", Now, [.. strikes.Select((strike, index) => Around(sheet, strike, OptionRight.Call, -200, -20 - (5 * index)))]);
        sheet.Revalue(Now).ShouldNotBeNull();

        sheet.OpportunitiesAt(Now, 2, Venues).Edges.Select(opportunity => opportunity.Strike).ShouldBe([66_000, 65_000, 64_000, 63_000, 62_000]);

        sheet.QuoteMarket("bybit", Now, [.. strikes.Select((strike, index) => Around(sheet, strike, OptionRight.Call, 100 + (5 * index), 400, 2))]);
        sheet.Revalue(Now).ShouldNotBeNull();
        sheet.OpportunitiesAt(Now, 2, Venues).CrossedMarkets.Select(opportunity => opportunity.Strike).ShouldBe([66_000, 65_000, 64_000, 63_000, 62_000]);
    }

    private static readonly VenueTradingTerms[] TwoVenues = [new("okx", "BTC", 0.01m), new("deribit", "BTC", 0.1m), new("deribit", "USDC", 0.2m)];

    private static (OptionChainPricingSheet Sheet, Guid Listed) RoutedSheet()
    {
        var (listed, unlisted) = (Guid.NewGuid(), Guid.NewGuid());
        var sheet = new OptionChainPricingSheet(
            new OptionChain(
                ChristmasChain,
                [new ListedOption(listed, OptionRight.Call, 62_000, VenueTerms: TwoVenues), new ListedOption(unlisted, OptionRight.Put, 62_000)],
                OptionChain.DefaultExpiryCutoff),
            CalibratedParameters,
            StalenessThreshold);
        sheet.QuoteSpot(new SpotQuote(60_000, Now));
        sheet.QuoteMarket("okx", Now, [Quoted(OptionRight.Call, 900, 1_000, 3), Quoted(OptionRight.Put, 1, 2, 50)]);
        sheet.QuoteMarket("deribit", Now, [Quoted(OptionRight.Call, 950, 1_010, 1.5), new VenueOptionQuote(63_000, OptionRight.Call, new OptionMarketQuote(1, 2, 0.5, 50, 50))]);
        sheet.QuoteMarket("binance", Now, [Quoted(OptionRight.Call, 990, 991, 50)]);
        return (sheet, listed);

        static VenueOptionQuote Quoted(OptionRight right, double bid, double ask, double amount) => new(62_000, right, new OptionMarketQuote(bid, ask, 0.5, amount, amount));
    }

    [Fact]
    public void An_option_is_routed_over_the_venues_that_list_it_by_their_size_step_currency_and_fee()
    {
        var (sheet, listed) = RoutedSheet();

        var toBuy = sheet.RouteAt(Now, listed, isToBuy: true, 4m).ShouldNotBeNull();
        var toSell = sheet.RouteAt(Now, listed, isToBuy: false, 1m).ShouldNotBeNull();

        toBuy.Route.Shares.Select(share => (share.Venue, share.Quantity, share.Price, share.FeesInDollars, string.Join(",", share.PremiumCurrencies)))
            .ShouldBe([("okx", 3m, 1_000, 54, "BTC"), ("deribit", 1m, 1_010, 18, "BTC,USDC")]);
        toBuy.BestSingleVenue.ShouldBeNull();
        toSell.Route.Shares.ShouldHaveSingleItem().Venue.ShouldBe("deribit");
        toSell.BestSingleVenue.ShouldNotBeNull().CostInDollars.ShouldBe(-932, 1e-9);
        (toBuy.SavedInDollars, toSell.SavedInDollars).ShouldBe((null, 0));
        new OptionRouting(toSell.Route with { QuantityWithoutVenue = 1m }, toSell.BestSingleVenue).SavedInDollars.ShouldBeNull();
        new OptionRouting(toSell.Route, toBuy.Route).SavedInDollars.ShouldNotBeNull().ShouldBe(toBuy.Route.CostInDollars + 932, 1e-9);
    }

    [Theory]
    [InlineData(true, 0.7, 0.6, 0.1)]
    [InlineData(false, 0.7, 0.4, 0.3)]
    public void An_order_takes_the_size_shown_on_its_own_side_in_the_largest_step_of_the_venue(bool isToBuy, double asked, double routed, double withoutVenue)
    {
        var (sheet, listed) = RoutedSheet();
        sheet.QuoteMarket("okx", Now + TimeSpan.FromMilliseconds(1), []);
        sheet.QuoteMarket("deribit", Now + TimeSpan.FromMilliseconds(1), [new VenueOptionQuote(62_000, OptionRight.Call, new OptionMarketQuote(950, 1_010, 0.5, 0.5, 9))]);

        var route = sheet.RouteAt(Now + TimeSpan.FromMilliseconds(1), listed, isToBuy, decimal.Round((decimal)asked, 1)).ShouldNotBeNull().Route;

        ((double)route.Shares.ShouldHaveSingleItem().Quantity, (double)route.QuantityWithoutVenue).ShouldBe((routed, withoutVenue));
    }

    [Fact]
    public void An_option_is_not_routed_without_a_fresh_spot_nor_over_a_silent_venue()
    {
        var (sheet, listed) = RoutedSheet();
        var later = Now + OptionChainPricingSheet.DefaultVenueQuoteStalenessThreshold + TimeSpan.FromSeconds(1);

        sheet.RouteAt(Now, Guid.NewGuid(), isToBuy: true, 1m).ShouldBeNull();
        sheet.RouteAt(Now + StalenessThreshold, listed, isToBuy: true, 1m).ShouldNotBeNull();
        sheet.RouteAt(Now + StalenessThreshold + TimeSpan.FromTicks(1), listed, isToBuy: true, 1m).ShouldBeNull();
        sheet.QuoteSpot(new SpotQuote(60_000, later));
        sheet.RouteAt(later, listed, isToBuy: true, 1m).ShouldNotBeNull().Route.QuantityWithoutVenue.ShouldBe(1m);
        sheet.QuoteSpot(new SpotQuote(60_000, sheet.Chain.ExpiresAt));
        sheet.RouteAt(sheet.Chain.ExpiresAt, listed, isToBuy: true, 1m).ShouldBeNull();
    }
}
