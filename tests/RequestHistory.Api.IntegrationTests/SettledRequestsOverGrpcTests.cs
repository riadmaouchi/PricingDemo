using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using RequestHistory.Contracts.Grpc;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Api.IntegrationTests;

public sealed class SettledRequestsOverGrpcTests(RequestHistoryApiFactory factory) : IClassFixture<RequestHistoryApiFactory>, IAsyncLifetime
{
    private static readonly DateTimeOffset Afternoon = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private RequestHistoryService.RequestHistoryServiceClient HistoryFor(params string[] scopes)
    {
        var channel = GrpcChannel.ForAddress(factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
        var token = TestAccessTokens.IssueFor(scopes);
        return new RequestHistoryService.RequestHistoryServiceClient(channel.Intercept(metadata =>
        {
            metadata.Add("Authorization", $"Bearer {token}");
            return metadata;
        }));
    }

    private static StreamSettledRequestsRequest Afternoons(int days) =>
        new() { UnderlyingSymbol = "btc", From = Timestamp.FromDateTimeOffset(Afternoon), Before = Timestamp.FromDateTimeOffset(Afternoon.AddDays(days)) };

    private static async Task<SettledRequest[]> ReadAsync(RequestHistoryService.RequestHistoryServiceClient history, StreamSettledRequestsRequest period) =>
        await history.StreamSettledRequests(period, cancellationToken: TestContext.Current.CancellationToken)
            .ResponseStream.ReadAllAsync(TestContext.Current.CancellationToken)
            .Select(response => response.Request)
            .ToArrayAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_backtest_reads_the_requests_of_an_underlying_in_the_order_they_settled_with_what_the_client_traded()
    {
        var call = new ArchivedLeg(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000.5m, "Call", 2, "Sell");
        var traded = new ArchivedRequest(
            Guid.CreateVersion7(), "client-1", "Call", [call], 0.1m, Afternoon.AddSeconds(-30), Afternoon.AddMinutes(1), RequestOutcome.Traded, new ArchivedTrade(Guid.CreateVersion7(), "Buy", 3_050.25m), null, []);
        var cancelled = traded with { RequestId = Guid.CreateVersion7(), SettledAt = Afternoon, Outcome = RequestOutcome.Cancelled, Trade = null };
        var ofAnotherUnderlying = cancelled with { RequestId = Guid.CreateVersion7(), Legs = [call with { UnderlyingSymbol = "ETH" }] };
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var archive = scope.ServiceProvider.GetRequiredService<IRequestArchive>();
            foreach (var request in new[] { traded, cancelled, ofAnotherUnderlying })
            {
                await archive.ArchiveAsync(request, TestContext.Current.CancellationToken);
            }
        }

        var settled = await ReadAsync(HistoryFor("request-history.read"), Afternoons(1));

        settled.Select(request => (request.RequestId, request.Outcome)).ShouldBe([(cancelled.RequestId.ToString(), "Cancelled"), (traded.RequestId.ToString(), "Traded")]);
        settled[0].Trade.ShouldBeNull();
        settled[1].ShouldBe(new SettledRequest
        {
            RequestId = traded.RequestId.ToString(),
            ClientId = "client-1",
            StrategyName = "Call",
            Legs =
            {
                new SettledLeg
                {
                    OptionId = call.OptionId.ToString(),
                    UnderlyingSymbol = "BTC",
                    ExpiryDate = "2026-12-25",
                    Strike = 62_000.5m.ToDecimalValue(),
                    Right = "Call",
                    Ratio = 2,
                    Direction = "Sell",
                },
            },
            Quantity = 0.1m.ToDecimalValue(),
            RequestedAt = Timestamp.FromDateTimeOffset(Afternoon.AddSeconds(-30)),
            SettledAt = Timestamp.FromDateTimeOffset(Afternoon.AddMinutes(1)),
            Outcome = "Traded",
            Trade = new SettledTrade { TradeId = traded.Trade!.TradeId.ToString(), ClientSide = "Buy", Price = 3_050.25m.ToDecimalValue() },
        });
    }

    [Fact]
    public async Task The_reading_needs_the_scope_of_the_desk_and_a_period_of_at_most_a_month()
    {
        (await Should.ThrowAsync<RpcException>(() => ReadAsync(HistoryFor("request-history.read-own"), Afternoons(1)))).StatusCode.ShouldBe(StatusCode.PermissionDenied);
        (await Should.ThrowAsync<RpcException>(() => ReadAsync(HistoryFor("request-history.read"), Afternoons(32)))).StatusCode.ShouldBe(StatusCode.InvalidArgument);
        (await Should.ThrowAsync<RpcException>(() => ReadAsync(HistoryFor("request-history.read"), new StreamSettledRequestsRequest { UnderlyingSymbol = "BTC" }))).StatusCode.ShouldBe(StatusCode.InvalidArgument);
    }
}
