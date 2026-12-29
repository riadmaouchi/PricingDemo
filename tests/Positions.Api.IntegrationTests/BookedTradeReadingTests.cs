using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using Positions.Contracts.Grpc;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Api.IntegrationTests;

public sealed class BookedTradeReadingTests(PositionsApiFactory factory) : IClassFixture<PositionsApiFactory>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = TestClock.Current.GetUtcNow();
    private static readonly PositionedOption Option = new(Guid.NewGuid(), "ETH", DateOnly.FromDateTime(Now.UtcDateTime.AddDays(30)), 3_000m, OptionRight.Put);

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DeskBookService.DeskBookServiceClient LedgerWithScope(string scope)
    {
        var channel = GrpcChannel.ForAddress(factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
        var token = TestAccessTokens.IssueFor(scope);
        return new DeskBookService.DeskBookServiceClient(channel.Intercept(metadata =>
        {
            metadata.Add("Authorization", $"Bearer {token}");
            return metadata;
        }));
    }

    private async Task<Guid> BookAsync(DeskSide side, decimal quantity, decimal price, TimeSpan age, TradeOrigin origin)
    {
        var tradeId = Guid.CreateVersion7();
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BookExecutedTrade>().BookAsync(new BookedTrade(tradeId, Option, side, quantity, price, Now - age, origin), TestContext.Current.CancellationToken);
        return tradeId;
    }

    private static Task<List<StreamBookedTradesResponse>> ReadAsync(DeskBookService.DeskBookServiceClient ledger, TimeSpan oldest, TimeSpan newest) =>
        ledger.StreamBookedTrades(
                new StreamBookedTradesRequest { ExecutedFrom = (Now - oldest).ToTimestamp(), ExecutedBefore = (Now - newest).ToTimestamp() },
                cancellationToken: TestContext.Current.CancellationToken)
            .ResponseStream.ReadAllAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken).AsTask();

    [Fact]
    public async Task The_trades_of_the_clients_are_read_over_a_period_from_the_side_of_the_desk()
    {
        var origin = new TradeOrigin(Guid.NewGuid(), "client-1", 1);
        var sold = await BookAsync(DeskSide.Sell, 1.5m, 120.25m, TimeSpan.FromHours(3), origin);
        var bought = await BookAsync(DeskSide.Buy, 2m, 99m, TimeSpan.FromHours(2), origin);
        await BookAsync(DeskSide.Buy, 4m, 10m, TimeSpan.FromHours(5), origin);
        await BookAsync(DeskSide.Buy, 5m, 10m, TimeSpan.FromMinutes(30), origin);
        await BookAsync(DeskSide.Buy, 6m, 10m, TimeSpan.FromHours(2), new TradeOrigin(Guid.Empty, "expiry", 0));

        var trades = await ReadAsync(LedgerWithScope("positions.read"), TimeSpan.FromHours(4), TimeSpan.FromHours(1));

        trades.Select(trade => (trade.TradeId, trade.UnderlyingSymbol, decimal.Parse(trade.DeskQuantity, CultureInfo.InvariantCulture), decimal.Parse(trade.Price, CultureInfo.InvariantCulture))).ShouldBe(
            [(sold.ToString("D"), "ETH", -1.5m, 120.25m), (bought.ToString("D"), "ETH", 2m, 99m)],
            ignoreOrder: true);
    }

    [Fact]
    public async Task The_open_positions_are_read_with_their_sign_and_a_flat_one_is_left_out()
    {
        var origin = new TradeOrigin(Guid.NewGuid(), "client-1", 1);
        var ledger = LedgerWithScope("positions.read");
        await BookAsync(DeskSide.Sell, 1.5m, 120.25m, TimeSpan.FromHours(3), origin);

        var open = await OpenPositionsAsync(ledger);
        await BookAsync(DeskSide.Buy, 1.5m, 99m, TimeSpan.FromHours(2), origin);

        var position = open.ShouldHaveSingleItem();
        (position.OptionId, position.UnderlyingSymbol, position.ExpiryDate).ShouldBe((Option.OptionId.ToString("D"), "ETH", Option.ExpiryDate.ToString("O", CultureInfo.InvariantCulture)));
        decimal.Parse(position.NetQuantity, CultureInfo.InvariantCulture).ShouldBe(-1.5m);
        (await OpenPositionsAsync(ledger)).ShouldBeEmpty();
    }

    private static Task<List<StreamOpenPositionsResponse>> OpenPositionsAsync(DeskBookService.DeskBookServiceClient ledger) =>
        ledger.StreamOpenPositions(new StreamOpenPositionsRequest(), cancellationToken: TestContext.Current.CancellationToken)
            .ResponseStream.ReadAllAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken).AsTask();

    [Theory]
    [InlineData("positions.read", 32, StatusCode.InvalidArgument)]
    [InlineData("instruments.read", 1, StatusCode.PermissionDenied)]
    public async Task A_period_too_long_or_a_reader_without_the_right_is_refused(string scope, int days, StatusCode expected)
    {
        var refused = await Should.ThrowAsync<RpcException>(() => ReadAsync(LedgerWithScope(scope), TimeSpan.FromDays(days), TimeSpan.Zero));

        refused.StatusCode.ShouldBe(expected);
    }
}
