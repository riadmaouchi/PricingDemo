using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Instruments.Contracts.Grpc;
using Instruments.UseCases;
using Microsoft.Extensions.DependencyInjection;
using EntityOptionRight = Instruments.Entities.OptionRight;
using EntityTickSizeSchedule = Instruments.Entities.TickSizeSchedule;
using EntityVenueListing = Instruments.Entities.VenueListing;
using ListedVenueOption = Instruments.Entities.ListedVenueOption;

namespace Instruments.Api.IntegrationTests;

public sealed class TradedExpiriesGrpcTests(InstrumentsApiFactory factory) : IClassFixture<InstrumentsApiFactory>
{
    private static readonly DateOnly NextMonthExpiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(31));

    private OptionChainCatalogService.OptionChainCatalogServiceClient CatalogFor(params string[] scopes)
    {
        var channel = GrpcChannel.ForAddress(factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
        var token = TestAccessTokens.IssueFor(scopes);
        return new OptionChainCatalogService.OptionChainCatalogServiceClient(channel.Intercept(metadata =>
        {
            metadata.Add("Authorization", $"Bearer {token}");
            return metadata;
        }));
    }

    private static ListOptionChainCommand Offering(string underlying, DateOnly expiryDate, params decimal[] strikes) =>
        new(underlying, expiryDate, strikes, [.. strikes.Select(strike => new ListedVenueOption(strike, EntityOptionRight.Call,
            new EntityVenueListing("binance", $"{underlying}-{expiryDate:yyyyMMdd}-{strike}-C", "USDT", 1m, 0.01m, EntityTickSizeSchedule.Uniform(1m))))]);

    private async Task ReconcileWithAsync(params ListOptionChainCommand[] offerings)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var reconciliation = new ReconcileOptionChains(
            [new OfferedChains(offerings)],
            services.GetRequiredService<ListOptionChain>(),
            services.GetRequiredService<IOptionContractRepository>(),
            services.GetRequiredService<IOptionContractListingNotifier>(),
            services.GetRequiredService<IInstrumentsUnitOfWork>(),
            TestClock.Current);
        await reconciliation.ExecuteAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Feeders_read_every_expiry_still_traded_with_the_number_of_its_traded_contracts()
    {
        var later = NextMonthExpiry.AddDays(7);
        await ReconcileWithAsync(Offering("FEEDCAT", NextMonthExpiry, 100m, 110m, 120m), Offering("FEEDCAT", later, 100m));
        await ReconcileWithAsync(Offering("FEEDCAT", NextMonthExpiry, 100m, 110m));

        var expiries = await CatalogFor("instruments.read").ListTradedExpiriesAsync(new ListTradedExpiriesRequest(), cancellationToken: TestContext.Current.CancellationToken);

        expiries.Expiries.Where(expiry => expiry.UnderlyingSymbol == "FEEDCAT")
            .Select(expiry => (expiry.ExpiryDate.ToDateOnly(), expiry.TradedContracts))
            .ShouldBe([(NextMonthExpiry, 2), (later, 1)]);
    }

    [Fact]
    public async Task An_expiry_whose_every_listing_was_delisted_is_no_longer_traded()
    {
        var expiry = NextMonthExpiry.AddDays(14);
        await ReconcileWithAsync(Offering("FEEDGONE", expiry, 100m));
        await ReconcileWithAsync(Offering("FEEDGONE", expiry));

        var expiries = await CatalogFor("instruments.read").ListTradedExpiriesAsync(new ListTradedExpiriesRequest(), cancellationToken: TestContext.Current.CancellationToken);

        expiries.Expiries.ShouldNotContain(traded => traded.UnderlyingSymbol == "FEEDGONE");
    }

    [Fact]
    public async Task A_caller_without_the_read_scope_cannot_list_the_traded_expiries()
    {
        var refused = await Should.ThrowAsync<RpcException>(() =>
            CatalogFor("instruments.write").ListTradedExpiriesAsync(new ListTradedExpiriesRequest(), cancellationToken: TestContext.Current.CancellationToken).ResponseAsync);

        refused.StatusCode.ShouldBe(StatusCode.PermissionDenied);
    }

    private sealed class OfferedChains(IReadOnlyList<ListOptionChainCommand> offerings) : IOptionChainCatalog
    {
        public string VenueName => "binance";

        public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            foreach (var offering in offerings)
            {
                yield return offering;
            }
        }
    }
}
