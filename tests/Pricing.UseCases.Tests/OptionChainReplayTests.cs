using Pricing.Entities;

namespace Pricing.UseCases.Tests;

public sealed class OptionChainReplayTests
{
    private static readonly DateTimeOffset Open = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly OptionChainKey ChristmasChain = new("BTC", new DateOnly(2026, 12, 25));
    private static readonly UnderlyingPricingParameters Calibrated = new(0.55, 0.04, 0, Version: 3);
    private static readonly double[] Strikes = [50_000, 55_000, 58_000, 60_000, 62_000, 65_000, 70_000];

    private static readonly ReplayCadence AsLive = new(
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromMinutes(2));

    private static readonly OptionChain Chain = new(
        ChristmasChain,
        [.. Strikes.SelectMany((strike, index) => new[]
        {
            new ListedOption(new Guid(index, 1, 0, new byte[8]), OptionRight.Call, strike),
            new ListedOption(new Guid(index, 2, 0, new byte[8]), OptionRight.Put, strike),
        })],
        OptionChain.DefaultExpiryCutoff);

    private static OptionChainReplay Replay(UnderlyingPricingParameters? parameters = null, ReplayCadence? cadence = null) =>
        new(Chain, parameters ?? Calibrated, cadence ?? AsLive);

    private static VenueSpotQuote Spot(string venue, double price, double seconds) => new(venue, price, Open.AddSeconds(seconds));

    private static ReplayedOptionQuote Option(string venue, OptionRight right, double strike, double bid, double ask, double seconds) =>
        new(venue, new VenueOptionTick($"{strike}-{right}", strike, right, new OptionMarketQuote(bid, ask, double.NaN), Open.AddSeconds(seconds)));

    private static RecordedChainMarket Market(IReadOnlyList<VenueSpotQuote> spot, IReadOnlyList<ReplayedOptionQuote>? options = null, IReadOnlyList<VenueSpotQuote>? stablecoin = null) =>
        new(spot, stablecoin ?? [], options ?? []);

    private static RecordedChainMarket QuotedAtVolatilities(int seconds)
    {
        var expiresAt = Chain.ExpiresAt;
        var spot = new List<VenueSpotQuote>();
        var options = new List<ReplayedOptionQuote>();
        for (var second = 0; second < seconds; second++)
        {
            var price = 60_000 + (100 * Math.Sin(second));
            spot.Add(Spot("coinbase", price, second));
            spot.Add(Spot("kraken", price + 5, second));
            foreach (var venue in new[] { "deribit", "okx" })
            {
                foreach (var strike in Strikes)
                {
                    foreach (var right in new[] { OptionRight.Call, OptionRight.Put })
                    {
                        var volatility = 0.5 + (0.3 * Math.Pow(Math.Log(strike / 60_000), 2)) + (0.01 * Math.Sin(second));
                        var value = BlackScholesModel.Value(new UnderlyingMarket(price, volatility, 0.04, 0), right, strike, YearFraction.Actual365Fixed(Open.AddSeconds(second), expiresAt)).TheoreticalValue;
                        options.Add(Option(venue, right, strike, value * 0.99, value * 1.01, second));
                    }
                }
            }
        }

        return Market(spot, options);
    }

    private static List<(DateTimeOffset At, double Spot, string? Source, string Values)> Journal(OptionChainReplay replay, RecordedChainMarket market, double seconds) =>
        [
            .. replay.Replay(market, Open, Open.AddSeconds(seconds)).Select(sheet => (
                sheet.LatestTheoreticalValues!.ValuedAt,
                sheet.LatestSpot!.Value.Price,
                sheet.LatestVolatilitySource,
                string.Join('|', sheet.LatestValuations.ToArray().Select(value => value.TheoreticalValue.ToString("R", System.Globalization.CultureInfo.InvariantCulture))))),
        ];

    [Fact]
    public void The_same_day_replayed_twice_gives_the_same_values_whatever_the_order_it_was_read_in()
    {
        var market = QuotedAtVolatilities(20);
        var shuffled = new RecordedChainMarket([.. market.Spot.Reverse()], [], [.. market.Options.Reverse()]);

        var first = Journal(Replay(), market, 20);

        first.Count.ShouldBe(20);
        first.Select(entry => entry.Values).Distinct().Count().ShouldBe(20);
        Journal(Replay(), market, 20).ShouldBe(first);
        Journal(Replay(), shuffled, 20).ShouldBe(first);
    }

    [Fact]
    public void The_replay_values_the_chain_as_the_live_pricing_sheet_does()
    {
        var market = QuotedAtVolatilities(1);
        var live = new OptionChainPricingSheet(Chain, Calibrated, AsLive.SpotStaleness, AsLive.VenueOptionQuoteStaleness);
        live.QuoteSpot(new SpotQuote(60_002.5, Open));
        live.Revalue(Open);
        foreach (var venue in market.Options.GroupBy(quote => quote.Venue))
        {
            live.QuoteMarket(venue.Key, Open, [.. venue.Select(quote => new VenueOptionQuote(quote.Tick.Strike, quote.Tick.Right, quote.Tick.Quote))]);
        }

        live.Revalue(Open.AddSeconds(1));

        var replayed = Replay().Replay(market, Open, Open.AddSeconds(1.1)).Last();

        replayed.LatestVolatilitySource.ShouldBe(live.LatestVolatilitySource);
        replayed.LatestSmile.ShouldNotBeNull();
        replayed.LatestValuations.ToArray().ShouldBe(live.LatestValuations.ToArray());
    }

    [Fact]
    public void A_sample_is_known_only_once_its_second_is_over_so_the_desk_never_sees_ahead()
    {
        var market = Market(
            [Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)],
            [Option("deribit", OptionRight.Call, 60_000, 3_000, 3_100, 2)]);

        var bids = Replay().Replay(market, Open, Open.AddSeconds(4))
            .Select(sheet => (At: sheet.LatestTheoreticalValues!.ValuedAt, Bid: sheet.LatestMarketQuotes[Array.IndexOf(Strikes, 60_000) * 2].BidPrice))
            .ToList();

        bids.Where(entry => entry.At < Open.AddSeconds(3)).ShouldAllBe(entry => double.IsNaN(entry.Bid));
        bids.Where(entry => entry.At >= Open.AddSeconds(3)).ShouldNotBeEmpty();
        bids.Where(entry => entry.At >= Open.AddSeconds(3)).ShouldAllBe(entry => entry.Bid.Equals(3_000));
    }

    [Fact]
    public void A_quiet_market_is_revalued_at_the_time_decay_rate_and_a_moving_one_at_the_revaluation_rate()
    {
        VenueSpotQuote[] quiet = [Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)];
        VenueSpotQuote[] moving = [.. quiet, Spot("coinbase", 60_010, 1.25), Spot("coinbase", 60_020, 1.3), Spot("coinbase", 60_030, 1.5)];

        Journal(Replay(), Market(quiet), 3).Select(entry => entry.At - Open)
            .ShouldBe([TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)]);
        Journal(Replay(), Market(moving), 3).Select(entry => (entry.At - Open).TotalSeconds)
            .ShouldBe([0, 1, 1.25, 1.5, 2.5]);
    }

    [Fact]
    public void An_option_quote_revalues_the_chain_as_soon_as_its_second_is_over_and_the_newest_one_is_kept()
    {
        var market = Market(
            [Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)],
            [Option("deribit", OptionRight.Call, 60_000, 3_020, 3_100, 1.5), Option("deribit", OptionRight.Call, 60_000, 3_010, 3_100, 0.25)]);

        Replay().Replay(market, Open, Open.AddSeconds(3))
            .Select(sheet => ((sheet.LatestTheoreticalValues!.ValuedAt - Open).TotalSeconds, sheet.LatestMarketQuotes[Array.IndexOf(Strikes, 60_000) * 2].BidPrice))
            .ShouldBe([(0, double.NaN), (1, double.NaN), (1.25, 3_010), (2.25, 3_010), (2.5, 3_020)]);
    }

    [Fact]
    public void Quotes_of_the_same_instant_are_taken_in_the_same_order_however_they_were_read()
    {
        ReplayedOptionQuote At(string venue, int venueCode, OptionRight right, double forward) =>
            new(venue, new VenueOptionTick($"60000-{right}", 60_000, right, new OptionMarketQuote(3_000, 3_100, double.NaN, BidVenue: venueCode, AskVenue: venueCode), Open), new VenueForwardQuote(forward, 60_000, true, Open));
        ReplayedOptionQuote[] quotes = [At("okx", 2, OptionRight.Put, 60_400), At("okx", 2, OptionRight.Call, 60_300), At("deribit", 1, OptionRight.Put, 60_200), At("deribit", 1, OptionRight.Call, 60_100)];

        foreach (var read in new[] { quotes, [.. quotes.Reverse()] })
        {
            var sheet = Replay().Replay(Market([Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)], read), Open, Open.AddSeconds(1.1)).Last();

            sheet.LatestMarketQuotes[Array.IndexOf(Strikes, 60_000) * 2].BidVenue.ShouldBe(1);
            (sheet.ForwardsByVenue["deribit"].Price, sheet.ForwardsByVenue["okx"].Price).ShouldBe((60_100, 60_300));
        }
    }

    [Fact]
    public void Nothing_is_valued_before_a_spot_two_venues_agree_on_nor_after_the_end_of_the_period()
    {
        var market = Market([Spot("coinbase", 60_000, 1), Spot("kraken", 60_000, 1), Spot("coinbase", 61_000, 2)]);

        Journal(Replay(), Market([]), 5).ShouldBeEmpty();
        Journal(Replay(), market, 2).Select(entry => (entry.At, entry.Spot)).ShouldBe([(Open.AddSeconds(1), 60_000)]);
    }

    [Fact]
    public void A_spot_no_venue_refreshes_is_flagged_stale_as_it_is_live()
    {
        var market = Market([Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)]);

        var stale = Replay().Replay(market, Open, Open.AddSeconds(8)).Select(sheet => sheet.LatestTheoreticalValues!.IsSpotStale).ToList();

        stale.ShouldBe([false, false, false, false, false, false, true, true]);
    }

    [Fact]
    public void A_venue_that_goes_silent_is_forgotten_as_it_is_live()
    {
        var market = Market(
            [Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)],
            [Option("deribit", OptionRight.Call, 60_000, 3_000, 3_100, 0)]);

        var quoted = Replay().Replay(market, Open, Open.AddSeconds(123)).Select(sheet => (At: sheet.LatestTheoreticalValues!.ValuedAt - Open, Venues: sheet.QuotesByVenue.Count)).ToList();

        quoted.Single(entry => entry.At == TimeSpan.FromSeconds(120)).Venues.ShouldBe(1);
        quoted.Single(entry => entry.At == TimeSpan.FromSeconds(121)).Venues.ShouldBe(0);
    }

    [Fact]
    public void An_expiry_without_put_call_parity_is_carried_by_the_futures_recorded_with_its_options()
    {
        ReplayedOptionQuote Forwarded(double forward, double seconds) =>
            Option("deribit", OptionRight.Call, 60_000, 3_000, 3_100, seconds) with { Forward = new VenueForwardQuote(forward, 60_000, true, Open.AddSeconds(seconds)) };
        VenueSpotQuote[] spot = [Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)];

        var carried = Replay().Replay(Market(spot, [Forwarded(60_900, 0)]), Open, Open.AddSeconds(2)).Last();
        carried.LatestCarrySource.ShouldBe(ChainPricingInputs.FromFutures);
        carried.LatestForward.ShouldBe(60_900, 0.5);

        Replay().Replay(Market(spot, [Option("deribit", OptionRight.Call, 60_000, 3_000, 3_100, 0)]), Open, Open.AddSeconds(2)).Last()
            .LatestCarrySource.ShouldBe(ChainPricingInputs.FromTheParameters);
        Replay().Replay(Market(spot, [Forwarded(60_900, 0), Forwarded(61_500, 1)]), Open, Open.AddSeconds(3)).Last()
            .ForwardsByVenue["deribit"].Price.ShouldBe(61_500);
    }

    [Fact]
    public void Tether_venues_are_converted_at_the_basis_read_at_its_refresh_rate()
    {
        var market = Market(
            [.. Enumerable.Range(0, 7).SelectMany(second => new[] { Spot("binance", 60_000, second), Spot("bybit", 60_000, second) })],
            stablecoin: [Spot("coinbase", 0.999, 0), Spot("kraken", 0.999, 0), Spot("coinbase", 1.001, 1), Spot("kraken", 1.001, 1)]);

        var spots = Replay().Replay(market, Open, Open.AddSeconds(7)).ToDictionary(sheet => (sheet.LatestTheoreticalValues!.ValuedAt - Open).TotalSeconds, sheet => sheet.LatestSpot!.Value.Price);

        spots[0].ShouldBe(59_940, 0.001);
        spots[4].ShouldBe(59_940, 0.001);
        spots[5].ShouldBe(60_060, 0.001);
    }

    [Fact]
    public void A_parameter_held_for_the_expiry_values_its_replay()
    {
        var held = Calibrated with { ExpiryHolds = [new ExpiryPricingHold(ChristmasChain.ExpiryDate, 0.9, null, null)] };

        var sheet = Replay(held).Replay(Market([Spot("coinbase", 60_000, 0), Spot("kraken", 60_000, 0)]), Open, Open.AddSeconds(1)).First();

        sheet.LatestModelVolatilities.ToArray().ShouldAllBe(volatility => volatility.Equals(0.9));
    }

    [Fact]
    public void A_replay_that_never_advances_is_refused_at_once() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Replay(cadence: AsLive with { Revaluation = TimeSpan.Zero }).Replay(Market([]), Open, Open.AddSeconds(1)));
}
