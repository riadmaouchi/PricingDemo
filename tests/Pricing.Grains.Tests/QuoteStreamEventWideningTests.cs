using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class QuoteStreamEventWideningTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);
    private static readonly ListedOption Lower = CallAt(60_000);
    private static readonly ListedOption Upper = CallAt(65_000);

    private async Task<IQuoteStreamGrain> OpenAsync(string underlyingSymbol, bool isPackage)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [Lower, Upper], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        StrategyLegRequest[]? legs = isPackage
            ? [new StrategyLegRequest(Lower.OptionId, 60_000m, "Call", 1, "Buy"), new StrategyLegRequest(Upper.OptionId, 65_000m, "Call", 1, "Sell")]
            : null;
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", Lower.OptionId, underlyingSymbol, expiry, 60_000m, "Call", 10m, isPackage ? "Call spread" : null, legs));
        return stream;
    }

    private static ListedOption CallAt(double strike) =>
        new(Guid.NewGuid(), OptionRight.Call, strike, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));

    private static async Task<QuoteStreamView> NextViewAsync(IQuoteStreamGrain stream, Func<QuoteStreamView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await foreach (var view in stream.WatchAsync(timeout.Token))
        {
            if (isExpected(view))
            {
                return view;
            }
        }

        throw new InvalidOperationException("The stream ended before the expected view.");
    }

    [Theory]
    [InlineData("RFSEVENT", false)]
    [InlineData("RFSEVENTSPREAD", true)]
    public async Task An_open_request_widens_when_an_event_comes_near_and_returns_to_its_rule_once_it_is_over(string underlyingSymbol, bool isPackage)
    {
        ScheduledEventsForTests.Shared.Schedule();
        var stream = await OpenAsync(underlyingSymbol, isPackage);
        var calm = await NextViewAsync(stream, view => view.Ask is not null);

        ScheduledEventsForTests.Shared.Schedule(TestClock.Current.GetUtcNow().AddMinutes(5));
        var widened = await NextViewAsync(stream, view => view.HalfSpreadInTicks == 6);
        ScheduledEventsForTests.Shared.Schedule(TestClock.Current.GetUtcNow().AddMinutes(-11));
        var back = await NextViewAsync(stream, view => view.HalfSpreadInTicks == 2);

        (calm.HalfSpreadInTicks, calm.SkewInTicks).ShouldBe((2, 1));
        widened.SkewInTicks.ShouldBe(1);
        back.Decisions.Count(decision => decision.DecidedBy == QuoteStreamGrain.AutoPricingRulesAuthor).ShouldBe(3);
    }

    [Theory]
    [InlineData("RFSEVENT", false)]
    [InlineData("RFSEVENTSPREAD", true)]
    public async Task A_request_arriving_around_an_event_is_wide_from_its_first_price(string underlyingSymbol, bool isPackage)
    {
        ScheduledEventsForTests.Shared.Schedule(TestClock.Current.GetUtcNow().AddMinutes(-1));

        var stream = await OpenAsync(underlyingSymbol, isPackage);
        var priced = await NextViewAsync(stream, view => view.Ask is not null);

        priced.HalfSpreadInTicks.ShouldBe(6);
        ScheduledEventsForTests.Shared.Schedule();
    }

    [Fact]
    public async Task A_price_the_trader_set_is_left_alone_when_an_event_comes_near()
    {
        ScheduledEventsForTests.Shared.Schedule();
        var stream = await OpenAsync("RFSEVENT", isPackage: false);
        await stream.AdjustAutomaticPricingAsync(3, 0, "alice");
        var chosen = await NextViewAsync(stream, view => view.HalfSpreadInTicks == 3 && view.Ask is not null);

        ScheduledEventsForTests.Shared.Schedule(TestClock.Current.GetUtcNow().AddMinutes(5));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("RFSEVENT").QuoteVenueSpotAsync("binance", 61_000, TestClock.Current.GetUtcNow());
        var repriced = await NextViewAsync(stream, view => view.QuoteVersion > chosen.QuoteVersion);

        repriced.HalfSpreadInTicks.ShouldBe(3);
        ScheduledEventsForTests.Shared.Schedule();
    }
}
