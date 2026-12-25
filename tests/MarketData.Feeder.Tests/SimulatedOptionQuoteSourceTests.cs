using MarketData.Adapters.Sources;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Feeder.Tests;

public sealed class SimulatedOptionQuoteSourceTests
{
    private static readonly DateTimeOffset Saturday = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    private static async Task<List<OptionQuoteUpdate>> FirstRoundAsync(SimulatedOptionQuoteOptions market, SimulatedPriceSourceOptions? spots = null, DateTimeOffset? from = null)
    {
        var clock = new FakeTimeProvider(from ?? Saturday);
        var source = new SimulatedOptionQuoteSource(Options.Create(spots ?? new SimulatedPriceSourceOptions()), Options.Create(market), clock);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var updates = new List<OptionQuoteUpdate>();
        var stopping = stop.Token;
        var reading = Task.Run(async () =>
        {
            await foreach (var update in source.StreamQuotesAsync(stopping))
            {
                updates.Add(update);
            }
        }, TestContext.Current.CancellationToken);
        while (!reading.IsCompleted && updates.Count == 0)
        {
            clock.Advance(market.QuoteInterval);
            await Task.Yield();
        }

        await stop.CancelAsync();
        try
        {
            await reading;
        }
        catch (OperationCanceledException)
        {
        }

        return updates;
    }

    [Fact]
    public async Task Every_listed_option_of_the_simulated_venue_is_quoted_each_round_on_the_simulated_spot()
    {
        var market = new SimulatedOptionQuoteOptions
        {
            WeeklyExpiries = 1,
            MonthlyExpiries = 0,
            LowestStrikeShare = 0.9m,
            HighestStrikeShare = 1.1m,
            Underlyings = [new SimulatedOptionUnderlying { Symbol = "BTC", ReferencePrice = 60_000m, StrikeStep = 1_000m }],
        };

        var round = (await FirstRoundAsync(market)).Take(26).ToList();

        round.Count.ShouldBe(26);
        round.ShouldAllBe(update => update.Venue == "simulated" && update.UnderlyingSymbol == "BTC" && update.ExpiryDate == new DateOnly(2026, 12, 25));
        round.Select(update => update.Quote.VenueSymbol).Distinct().Count().ShouldBe(26);
        round.First().Quote.VenueSymbol.ShouldBe("SIM-BTC-25DEC26-54000-C");
        round.ShouldAllBe(update => update.Quote.MarkImpliedVolatility == 0.55 && update.Quote.AskPrice > 0);
        var quotedAt = round[0].QuotedAt;
        quotedAt.Ticks.ShouldBe(quotedAt.Ticks - (quotedAt.Ticks % TimeSpan.TicksPerSecond));
        quotedAt.ShouldBeGreaterThan(Saturday);
        round.ShouldAllBe(update => update.QuotedAt == quotedAt && update.Quote.QuotedAt == quotedAt);
        var spot = new SimulatedPriceSourceOptions().SpotPathOf(SimulatedPriceSourceOptions.DefaultUnderlyings[0]).PriceAt(quotedAt);
        var atTheMoney = round.Single(update => update.Quote.VenueSymbol == "SIM-BTC-25DEC26-60000-C").Quote;
        atTheMoney.ShouldBe(SimulatedOptionMarket.QuoteOf("SIM-BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, spot, SimulatedOptionMarket.YearsToExpiry(new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero), quotedAt), 0.55, quotedAt));
    }

    [Fact]
    public async Task Index_options_are_quoted_while_their_exchange_is_open_on_the_expiries_it_trades()
    {
        var market = new SimulatedOptionQuoteOptions { WeeklyExpiries = 2, MonthlyExpiries = 0 };

        var whileClosed = await FirstRoundAsync(market);
        var whileOpen = await FirstRoundAsync(market, from: new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));

        whileClosed.Select(update => update.UnderlyingSymbol).Distinct().ShouldBe(["BTC", "ETH"]);
        whileOpen.Where(update => update.UnderlyingSymbol == "SPX").Select(update => update.ExpiryDate).Distinct()
            .ShouldBe([new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 31)]);
        whileOpen.Where(update => update.UnderlyingSymbol == "BTC").Select(update => update.ExpiryDate).Distinct()
            .ShouldBe([new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 1)]);
    }

    [Fact]
    public async Task An_underlying_without_a_simulated_spot_is_never_quoted()
    {
        var market = new SimulatedOptionQuoteOptions
        {
            QuoteInterval = TimeSpan.FromSeconds(2),
            WeeklyExpiries = 1,
            MonthlyExpiries = 0,
            LowestStrikeShare = 1m,
            HighestStrikeShare = 1m,
            Underlyings =
            [
                new SimulatedOptionUnderlying { Symbol = "DOGE", ReferencePrice = 1m, StrikeStep = 1m },
                new SimulatedOptionUnderlying { Symbol = "ETH", ReferencePrice = 3_000m, StrikeStep = 50m },
            ],
        };

        var round = (await FirstRoundAsync(market)).Take(2).ToList();

        round.Select(update => update.Quote.VenueSymbol).ShouldBe(["SIM-ETH-25DEC26-3000-C", "SIM-ETH-25DEC26-3000-P"]);
        new SimulatedOptionQuoteSource(Options.Create(new SimulatedPriceSourceOptions()), Options.Create(market), new FakeTimeProvider(Saturday)).Venue.ShouldBe("simulated");
    }

    [Fact]
    public void The_defaults_mirror_the_simulated_catalog_of_instruments()
    {
        var market = new SimulatedOptionQuoteOptions();

        market.EffectiveUnderlyings.Select(underlying => (underlying.Symbol, underlying.ReferencePrice, underlying.StrikeStep)).ShouldBe([("BTC", 60_000m, 1_000m), ("ETH", 3_000m, 50m), ("SPX", 6_800m, 100m)]);
        (market.WeeklyExpiries, market.MonthlyExpiries, market.LowestStrikeShare, market.HighestStrikeShare, market.QuoteInterval).ShouldBe((4, 2, 0.5m, 1.5m, TimeSpan.FromSeconds(1)));
        new SimulatedOptionQuoteOptions { Underlyings = [new SimulatedOptionUnderlying { Symbol = "SOL" }] }.EffectiveUnderlyings.Single().Symbol.ShouldBe("SOL");
    }
}
