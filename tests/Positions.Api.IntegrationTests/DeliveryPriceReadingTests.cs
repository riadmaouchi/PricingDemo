using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Positions.Contracts.Grpc;
using Positions.UseCases;

namespace Positions.Api.IntegrationTests;

public sealed class DeliveryPriceReadingTests(PositionsApiFactory factory) : IClassFixture<PositionsApiFactory>
{
    private sealed class OnePublishedPrice : IDeliveryPrices
    {
        public Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken) =>
            Task.FromResult<decimal?>(underlyingSymbol == "BTC" ? 63_500.25m : null);
    }

    private static readonly string Yesterday = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(-1).ToString("O");

    private DeliveryPriceService.DeliveryPriceServiceClient LedgerWithScopes(params string[] scopes)
    {
        var server = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton<IDeliveryPrices>(new OnePublishedPrice()))).Server;
        var channel = GrpcChannel.ForAddress(server.BaseAddress, new GrpcChannelOptions { HttpHandler = server.CreateHandler() });
        var token = TestAccessTokens.IssueFor(scopes);
        return new DeliveryPriceService.DeliveryPriceServiceClient(channel.Intercept(metadata =>
        {
            metadata.Add("Authorization", $"Bearer {token}");
            return metadata;
        }));
    }

    [Fact]
    public async Task The_price_of_an_expired_option_is_read_exactly_and_a_missing_one_is_said_missing()
    {
        var ledger = LedgerWithScopes("positions.read");

        var bitcoin = await ledger.FindDeliveryPriceAsync(new FindDeliveryPriceRequest { UnderlyingSymbol = "btc", ExpiryDate = Yesterday }, cancellationToken: TestContext.Current.CancellationToken);
        var ether = await ledger.FindDeliveryPriceAsync(new FindDeliveryPriceRequest { UnderlyingSymbol = "ETH", ExpiryDate = Yesterday }, cancellationToken: TestContext.Current.CancellationToken);

        bitcoin.Price.ShouldBe("63500.25");
        ether.HasPrice.ShouldBeFalse();
    }

    [Theory]
    [InlineData("positions.read", "BTC", "25/12/2026", StatusCode.InvalidArgument)]
    [InlineData("positions.read", " ", "2026-12-25", StatusCode.InvalidArgument)]
    [InlineData("instruments.read", "BTC", "2026-12-25", StatusCode.PermissionDenied)]
    public async Task A_reading_without_a_date_an_underlying_or_the_right_is_refused(string scope, string underlyingSymbol, string expiryDate, StatusCode expected)
    {
        var refused = await Should.ThrowAsync<RpcException>(() => LedgerWithScopes(scope).FindDeliveryPriceAsync(
            new FindDeliveryPriceRequest { UnderlyingSymbol = underlyingSymbol, ExpiryDate = expiryDate }, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync);

        refused.StatusCode.ShouldBe(expected);
    }
}
