using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using NSubstitute;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class HedgeComparisonEndpointsTests
{
    private const string Comparisons = "/v1/hedge-comparisons";
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static HedgeComparisonRequest Request => new(" btc ", "Sell", 10m, Start, Start.AddMinutes(10), [new("Twap"), new("Pov", 0.6m)], 60);

    private static IRecordedMarket Recorded(IReadOnlyList<MarketSample>? market)
    {
        var recorded = Substitute.For<IRecordedMarket>();
        recorded.SpotSamplesAsync("BTC", default, default, default).ReturnsForAnyArgs(market);
        recorded.TradedSecondsAsync("BTC", default, default, default).ReturnsForAnyArgs([new MarketSample(Start.AddMinutes(1), 100m, 4m)]);
        return recorded;
    }

    private static IReadOnlyList<MarketSample> FlatMarket => [new(Start.AddMinutes(-1), 100m, 0m), new(Start.AddMinutes(5), 100m, 0m)];

    private static HttpClient ClientOf(BacktesterFactory backtester, params string[] scopes)
    {
        var client = backtester.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    private static async Task<HttpResponseMessage> CompareAsync(BacktesterFactory backtester, HedgeComparisonRequest request, string scope = "backtests.run")
    {
        using var client = ClientOf(backtester, scope);
        return await client.PostAsJsonAsync(Comparisons, request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_trader_compares_settings_on_a_recorded_period()
    {
        await using var backtester = new BacktesterFactory(Recorded(FlatMarket));

        using var response = await CompareAsync(backtester, Request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var comparison = (await response.Content.ReadFromJsonAsync<HedgeComparisonResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        (comparison.UnderlyingSymbol, comparison.MarketSamples, comparison.ArrivalPrice, comparison.PeriodTimeWeightedPrice, comparison.PeriodVolumeWeightedPrice, comparison.PeriodTradedVolume)
            .ShouldBe(("BTC", 2, 100m, 100m, 100m, 4m));
        var twap = comparison.Hedges[0];
        (twap.Strategy, twap.Refusal, twap.State, twap.Filled, twap.AveragePrice).ShouldBe(("Twap", null, "Done", 10m, 100m));
        (twap.SlippageAgainstArrival, twap.SlippageAgainstTimeWeightedPrice, twap.SlippageAgainstVolumeWeightedPrice, twap.FollowsVolumeProfile).ShouldBe((0m, 0m, 0m, false));
        (twap.Remaining[0], twap.Remaining[^1].Units).ShouldBe((new RemainingHedgeResponse(Start, 10m), 0m));
        (comparison.Hedges[1].ParticipationRate, comparison.Hedges[1].Refusal, comparison.Hedges[1].State).ShouldBe((0.6m, "ParticipationRateOutOfRange", null));
    }

    [Fact]
    public async Task A_long_replay_is_drawn_with_few_points_and_always_its_last()
    {
        await using var backtester = new BacktesterFactory(Recorded(FlatMarket));

        using var response = await CompareAsync(backtester, Request with { EndsAt = Start.AddHours(1), SliceSeconds = 1, Settings = [new("Twap")] });

        var remaining = (await response.Content.ReadFromJsonAsync<HedgeComparisonResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull().Hedges.ShouldHaveSingleItem().Remaining;
        remaining.Count.ShouldBeInRange(ComparedHedgeResponse.MostPoints / 2, ComparedHedgeResponse.MostPoints + 1);
        (remaining[0].At, remaining[^1].Units).ShouldBe((Start, 0m));
    }

    public static TheoryData<string, HedgeComparisonRequest> Refused => new()
    {
        { "underlyingSymbol", Request with { UnderlyingSymbol = " " } },
        { "side", Request with { Side = "buy" } },
        { "side", Request with { Side = "1" } },
        { "units", Request with { Units = 0m } },
        { "limitPrice", Request with { LimitPrice = 0m } },
        { "sliceSeconds", Request with { SliceSeconds = 0 } },
        { "sliceSeconds", Request with { SliceSeconds = 3_601 } },
        { "endsAt", Request with { EndsAt = Start } },
        { "endsAt", Request with { EndsAt = Start.AddDays(1).AddTicks(1) } },
        { "endsAt", Request with { StartsAt = TestClock.Current.GetUtcNow().AddHours(-1), EndsAt = TestClock.Current.GetUtcNow() } },
        { "settings", Request with { Settings = null } },
        { "settings", Request with { Settings = [] } },
        { "settings", Request with { Settings = [new("Twap"), new("Twap"), new("Twap"), new("Twap"), new("Twap")] } },
        { "settings", Request with { Settings = [null] } },
        { "settings", Request with { Settings = [new("Resting")] } },
        { "settings", Request with { Settings = [new("Twap"), new("Iceberg")] } },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task What_cannot_be_replayed_is_refused_by_its_name_before_the_history_is_read(string field, HedgeComparisonRequest request)
    {
        var recorded = Recorded(FlatMarket);
        await using var backtester = new BacktesterFactory(recorded);

        using var response = await CompareAsync(backtester, request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        problem.RootElement.GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
        recorded.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_widest_request_allowed_is_replayed()
    {
        await using var backtester = new BacktesterFactory(Recorded(FlatMarket));

        using var response = await CompareAsync(backtester, Request with { EndsAt = Start.AddDays(1), SliceSeconds = 3_600, Settings = [new("Twap"), new("Vwap"), new("Pov", 0.1m), new("Twap")] });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_period_that_was_not_recorded_has_no_hedge_to_compare()
    {
        await using var backtester = new BacktesterFactory(Recorded([]));

        using var response = await CompareAsync(backtester, Request);

        var comparison = (await response.Content.ReadFromJsonAsync<HedgeComparisonResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        (comparison.MarketSamples, comparison.ArrivalPrice, comparison.PeriodTradedVolume, comparison.Hedges.Count).ShouldBe((0, null, 0m, 0));
    }

    [Fact]
    public async Task Without_a_market_history_the_backtester_says_it_is_unavailable()
    {
        await using var backtester = new BacktesterFactory();

        using var response = await CompareAsync(backtester, Request);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Only_a_caller_granted_backtests_may_run_one()
    {
        await using var backtester = new BacktesterFactory(Recorded(FlatMarket));
        using var anonymous = backtester.CreateClient();

        using var withoutToken = await anonymous.PostAsJsonAsync(Comparisons, Request, TestContext.Current.CancellationToken);
        using var withAnotherScope = await CompareAsync(backtester, Request, "positions.read");

        (withoutToken.StatusCode, withAnotherScope.StatusCode).ShouldBe((HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden));
    }
}
