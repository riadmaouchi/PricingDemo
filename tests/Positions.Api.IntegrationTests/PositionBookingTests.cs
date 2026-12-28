using System.Net;
using System.Net.Http.Headers;
using Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Positions.Adapters.Persistence;
using Positions.Entities;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Api.IntegrationTests;

public sealed class PositionBookingTests(PositionsApiFactory factory) : IClassFixture<PositionsApiFactory>, IAsyncLifetime
{
    private static readonly TimeSpan BookingTimeout = TimeSpan.FromSeconds(30);

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record PositionRead(Guid OptionId, string UnderlyingSymbol, decimal NetQuantity, decimal AverageOpenPrice, decimal RealizedProfitAndLoss, int TradeCount);

    private sealed record UnderlyingResultRead(string UnderlyingSymbol, decimal? Result, int OptionsMeasured, int OptionsNotMeasured);

    private HttpClient TraderWithScopes(params string[] scopes)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    private static TradeExecuted ClientTrade(Guid optionId, string clientSide, decimal quantity, decimal price, string underlyingSymbol = "BTC") =>
        new(Guid.CreateVersion7(), Guid.NewGuid(), "client-1", optionId, underlyingSymbol, new DateOnly(2026, 12, 25), 62_000m, "Call", clientSide, quantity, price, 1, TestClock.Current.GetUtcNow());

    private async Task PublishAsync(TradeExecuted trade, string? messageId = null) =>
        await factory.Services.GetRequiredService<IMessagePublisher>().PublishIdempotentlyAsync(
            QuotingTopics.TradesExecuted, trade.RequestId.ToString(), messageId ?? trade.TradeId.ToString(), trade, TestContext.Current.CancellationToken);

    private static async Task<PositionRead> PositionOnceBookedAsync(HttpClient trader, Guid optionId, Func<PositionRead, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(BookingTimeout);
        while (true)
        {
            var positions = await trader.GetFromJsonAsync<PositionRead[]>("/v1/positions", timeout.Token);
            if (positions!.SingleOrDefault(candidate => candidate.OptionId == optionId) is { } position && isExpected(position))
            {
                return position;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }
    }

    [Fact]
    public async Task A_booked_trade_names_the_request_the_client_and_the_quote_version_it_was_executed_on()
    {
        var optionId = Guid.NewGuid();
        var trade = ClientTrade(optionId, "Buy", 1m, 3_000m) with { ClientId = "client-7", QuoteVersion = 42 };
        await PublishAsync(trade);
        await PositionOnceBookedAsync(TraderWithScopes("positions.read"), optionId, position => position.TradeCount == 1);

        await using var scope = factory.Services.CreateAsyncScope();
        var booked = await scope.ServiceProvider.GetRequiredService<PositionsDbContext>().BookedTrades.AsNoTracking()
            .SingleAsync(candidate => candidate.TradeId == trade.TradeId, TestContext.Current.CancellationToken);

        (booked.RequestId, booked.ClientId, booked.QuoteVersion).ShouldBe((trade.RequestId, "client-7", 42L));
    }

    [Fact]
    public async Task A_trade_a_client_executed_on_a_stream_becomes_a_desk_position()
    {
        var trader = TraderWithScopes("positions.read");
        var optionId = Guid.NewGuid();

        await PublishAsync(ClientTrade(optionId, "Buy", 2m, 3_000m));
        await PublishAsync(ClientTrade(optionId, "Sell", 1m, 2_900m));

        var position = await PositionOnceBookedAsync(trader, optionId, booked => booked.TradeCount == 2);
        position.NetQuantity.ShouldBe(-1m);
        position.AverageOpenPrice.ShouldBe(3_000m);
        position.RealizedProfitAndLoss.ShouldBe(100m);
    }

    [Fact]
    public async Task An_index_position_read_back_from_the_database_still_counts_a_hundred_units_per_contract()
    {
        var trader = TraderWithScopes("positions.read");
        var optionId = Guid.NewGuid();
        await PublishAsync(ClientTrade(optionId, "Buy", 2m, 90m, underlyingSymbol: "SPX"));
        await PositionOnceBookedAsync(trader, optionId, booked => booked.TradeCount == 1);

        await PublishAsync(ClientTrade(optionId, "Sell", 1m, 80m, underlyingSymbol: "SPX"));

        var position = await PositionOnceBookedAsync(trader, optionId, booked => booked.TradeCount == 2);
        position.RealizedProfitAndLoss.ShouldBe(1_000m);
    }

    [Fact]
    public async Task A_trade_delivered_twice_is_booked_once()
    {
        var trader = TraderWithScopes("positions.read");
        var optionId = Guid.NewGuid();
        var trade = ClientTrade(optionId, "Buy", 3m, 3_000m);

        await PublishAsync(trade);
        await PublishAsync(trade, messageId: Guid.NewGuid().ToString());
        await PublishAsync(ClientTrade(optionId, "Buy", 1m, 3_000m));

        var position = await PositionOnceBookedAsync(trader, optionId, booked => booked.TradeCount == 2);
        position.NetQuantity.ShouldBe(-4m);
    }

    [Fact]
    public async Task Trades_booked_at_the_same_time_on_one_option_are_all_kept()
    {
        var optionId = Guid.NewGuid();
        var option = new PositionedOption(optionId, "BTC", new DateOnly(2026, 12, 25), 62_000m, OptionRight.Call);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<BookExecutedTrade>()
                .BookAsync(new BookedTrade(Guid.CreateVersion7(), option, DeskSide.Sell, 1m, 3_000m, TestClock.Current.GetUtcNow(), new TradeOrigin(Guid.NewGuid(), "client-1", 1)), TestContext.Current.CancellationToken);
        }));

        outcomes.ShouldAllBe(outcome => outcome == BookingOutcome.Booked);
        var position = await PositionOnceBookedAsync(TraderWithScopes("positions.read"), optionId, booked => booked.TradeCount == 3);
        position.NetQuantity.ShouldBe(-3m);
    }

    [Fact]
    public async Task Positions_are_listed_for_one_underlying()
    {
        var trader = TraderWithScopes("positions.read");
        var bitcoinOption = Guid.NewGuid();
        await PublishAsync(ClientTrade(bitcoinOption, "Buy", 1m, 3_000m));
        await PublishAsync(ClientTrade(Guid.NewGuid(), "Buy", 1m, 150m, underlyingSymbol: "ETH"));
        await PositionOnceBookedAsync(trader, bitcoinOption, booked => booked.TradeCount == 1);

        var ether = await trader.GetFromJsonAsync<PositionRead[]>("/v1/positions?underlyingSymbol=eth", TestContext.Current.CancellationToken);

        ether.ShouldNotBeNull().ShouldAllBe(position => position.UnderlyingSymbol == "ETH");
    }

    [Fact]
    public async Task The_movements_of_a_period_tell_what_the_desk_held_at_both_ends_and_what_it_paid_in_between()
    {
        var morning = new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
        var evening = morning.AddHours(18);
        PositionedOption OptionOf(decimal strike, string underlying = "BTC") => new(Guid.NewGuid(), underlying, new DateOnly(2027, 1, 29), strike, OptionRight.Call, underlying == "SPX" ? 100m : 1m);
        var kept = OptionOf(60_000m);
        var traded = OptionOf(61_000m, "SPX");
        var closedBefore = OptionOf(62_000m);
        var openedAfter = OptionOf(63_000m);
        var openedAndClosed = OptionOf(64_000m);
        await using var scope = factory.Services.CreateAsyncScope();
        var booking = scope.ServiceProvider.GetRequiredService<BookExecutedTrade>();
        Task BookAsync(PositionedOption option, DeskSide side, decimal quantity, decimal price, DateTimeOffset executedAt) =>
            booking.BookAsync(new BookedTrade(Guid.CreateVersion7(), option, side, quantity, price, executedAt, new TradeOrigin(Guid.NewGuid(), "client-1", 1)), TestContext.Current.CancellationToken);
        await BookAsync(kept, DeskSide.Sell, 2m, 100m, morning.AddTicks(-10));
        await BookAsync(traded, DeskSide.Buy, 1m, 10m, morning.AddDays(-1));
        await BookAsync(traded, DeskSide.Buy, 3m, 11m, morning);
        await BookAsync(traded, DeskSide.Sell, 1m, 12m, evening.AddTicks(-10));
        await BookAsync(traded, DeskSide.Sell, 2m, 50m, evening);
        await BookAsync(closedBefore, DeskSide.Buy, 1m, 10m, morning.AddDays(-2));
        await BookAsync(closedBefore, DeskSide.Sell, 1m, 10m, morning.AddDays(-1));
        await BookAsync(openedAfter, DeskSide.Buy, 1m, 10m, evening.AddHours(1));
        await BookAsync(openedAndClosed, DeskSide.Sell, 1m, 9m, morning.AddHours(1));
        await BookAsync(openedAndClosed, DeskSide.Buy, 1m, 7m, morning.AddHours(2));

        var movements = await scope.ServiceProvider.GetRequiredService<IPositionBook>().ListMovementsAsync(morning, evening, TestContext.Current.CancellationToken);

        movements.OrderBy(movement => movement.Option.Strike).ShouldBe(
        [
            new OptionMovement(kept, -2m, -2m, 0m),
            new OptionMovement(traded, 1m, 3m, 21m),
            new OptionMovement(openedAndClosed, 0m, 0m, -2m),
        ]);
    }

    [Fact]
    public async Task The_result_of_a_period_counts_the_options_it_has_no_recorded_price_for()
    {
        var trader = TraderWithScopes("positions.read");
        var optionId = Guid.NewGuid();
        await PublishAsync(ClientTrade(optionId, "Buy", 1m, 3_000m));
        await PositionOnceBookedAsync(trader, optionId, booked => booked.TradeCount == 1);
        var now = TestClock.Current.GetUtcNow();
        string ResultOver(DateTimeOffset from, DateTimeOffset to) => $"/v1/positions/result?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";

        var results = await trader.GetFromJsonAsync<UnderlyingResultRead[]>(ResultOver(now.AddHours(-1), now.AddMinutes(1)), TestContext.Current.CancellationToken);
        using var backwards = await trader.GetAsync(ResultOver(now, now.AddHours(-1)), TestContext.Current.CancellationToken);
        using var withoutScope = await TraderWithScopes("instruments.read").GetAsync(ResultOver(now.AddHours(-1), now), TestContext.Current.CancellationToken);

        results.ShouldNotBeNull().Select(result => (result.UnderlyingSymbol, result.Result, result.OptionsMeasured, result.OptionsNotMeasured)).ShouldBe([("BTC", null, 0, 1)]);
        backwards.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        withoutScope.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Positions_need_the_positions_read_scope()
    {
        using var anonymous = await factory.CreateClient().GetAsync("/v1/positions", TestContext.Current.CancellationToken);
        using var withoutScope = await TraderWithScopes("instruments.read").GetAsync("/v1/positions", TestContext.Current.CancellationToken);

        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        withoutScope.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
