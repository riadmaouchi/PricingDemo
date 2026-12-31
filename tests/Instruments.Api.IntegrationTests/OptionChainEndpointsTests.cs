using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Instruments.Contracts;
using Instruments.Entities;
using Instruments.UseCases;
using Messaging;
using Messaging.Nats;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Instruments.Api.IntegrationTests;

public sealed class OptionChainEndpointsTests(InstrumentsApiFactory factory) : IClassFixture<InstrumentsApiFactory>
{
    private static readonly DateOnly NextMonthExpiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));

    private HttpClient ClientWithScopes(params string[] scopes)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    [Fact]
    public async Task Anonymous_caller_is_rejected()
    {
        using var response = await factory.CreateClient().GetAsync("/v1/option-contracts", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Liveness_probe_is_reachable_without_token()
    {
        using var response = await factory.CreateClient().GetAsync("/alive", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var liveness = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        liveness.GetProperty("status").GetString().ShouldBe("Healthy");
        liveness.GetProperty("version").GetString().ShouldBe(ServiceDefaults.ServiceVersion.Current);
        ServiceDefaults.ServiceVersion.Current.ShouldContain("-dev");
    }

    [Fact]
    public async Task Listing_a_chain_without_the_write_scope_is_forbidden()
    {
        using var response = await ClientWithScopes("instruments.read").PostAsJsonAsync(
            "/v1/option-chains",
            new { underlyingSymbol = "FORBIDDEN", expiryDate = NextMonthExpiry, strikes = new[] { 100m } },
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_listing_sent_without_a_body_is_refused_as_such_and_not_as_an_unknown_address()
    {
        using var response = await ClientWithScopes("instruments.write").PostAsync("/v1/option-chains", null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Listed_chain_is_browsable_and_its_listing_is_published_on_the_bus_through_the_outbox()
    {
        var listingEvent = WaitForChainListedEventAsync("INTEGRATION");

        using var created = await ClientWithScopes("instruments.write").PostAsJsonAsync(
            "/v1/option-chains",
            new { underlyingSymbol = "integration", expiryDate = NextMonthExpiry, strikes = new[] { 90m, 110m } },
            TestContext.Current.CancellationToken);
        var chain = await ClientWithScopes("instruments.read").GetFromJsonAsync<IReadOnlyList<OptionContractDescription>>(
            $"/v1/option-chains/INTEGRATION/{NextMonthExpiry:yyyy-MM-dd}",
            TestContext.Current.CancellationToken);

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        chain.ShouldNotBeNull().Select(contract => contract.Symbol).ShouldBe(
        [
            $"INTEGRATION-{NextMonthExpiry:yyyyMMdd}-C-90", $"INTEGRATION-{NextMonthExpiry:yyyyMMdd}-P-90",
            $"INTEGRATION-{NextMonthExpiry:yyyyMMdd}-C-110", $"INTEGRATION-{NextMonthExpiry:yyyyMMdd}-P-110",
        ]);
        var published = await listingEvent;
        published.ExpiryDate.ShouldBe(NextMonthExpiry);
        published.ContractCount.ShouldBe(4);
    }

    [Fact]
    public async Task Venue_listings_with_stepped_tick_sizes_are_persisted_and_served()
    {
        var expiry = NextMonthExpiry.AddDays(3);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var listOptionChain = scope.ServiceProvider.GetRequiredService<ListOptionChain>();
            await listOptionChain.ExecuteAsync(
                new ListOptionChainCommand(
                    "VENUES",
                    expiry,
                    [100m],
                    [new ListedVenueOption(100m, OptionRight.Call, new VenueListing("deribit", "VENUES-CALL-100", "BTC", 1m, 0.1m, new TickSizeSchedule(0.0001m, [new TickSizeStep(0.005m, 0.0005m)])))]),
                TestContext.Current.CancellationToken);
        }

        var chain = await ClientWithScopes("instruments.read").GetFromJsonAsync<IReadOnlyList<OptionContractDescription>>(
            $"/v1/option-chains/VENUES/{expiry:yyyy-MM-dd}",
            TestContext.Current.CancellationToken);

        var call = chain.ShouldNotBeNull().Single(contract => contract.Right == OptionRightDescription.Call);
        var listing = call.VenueListings.ShouldHaveSingleItem();
        listing.VenueSymbol.ShouldBe("VENUES-CALL-100");
        listing.BaseTickSize.ShouldBe(0.0001m);
        listing.TickSizeSteps.ShouldBe([new TickSizeStepDescription(0.005m, 0.0005m)]);
        chain.Single(contract => contract.Right == OptionRightDescription.Put).VenueListings.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reconciliation_revises_and_delists_venue_listings_in_postgres()
    {
        var expiry = NextMonthExpiry.AddDays(5);
        static ListOptionChainCommand Offering(DateOnly expiryDate, decimal tickSize, params decimal[] strikes) =>
            new("RECONCILED", expiryDate, strikes, [.. strikes.Select(strike => new ListedVenueOption(strike, OptionRight.Call, new VenueListing("binance", $"RECONCILED-{strike}-C", "USDT", 1m, 0.01m, TickSizeSchedule.Uniform(tickSize))))]);

        await ReconcileWithAsync(Offering(expiry, 5m, 100m, 110m));
        var revision = await ReconcileWithAsync(Offering(expiry, 1m, 100m));

        revision.RevisedListings.ShouldBe(1);
        revision.DelistedListings.ShouldBe(1);
        var chain = await ClientWithScopes("instruments.read").GetFromJsonAsync<IReadOnlyList<OptionContractDescription>>(
            $"/v1/option-chains/RECONCILED/{expiry:yyyy-MM-dd}",
            TestContext.Current.CancellationToken);
        var calls = chain.ShouldNotBeNull().Where(contract => contract.Right == OptionRightDescription.Call).ToDictionary(contract => contract.Strike);
        calls[100m].VenueListings.ShouldHaveSingleItem().BaseTickSize.ShouldBe(1m);
        var delisted = calls[110m].VenueListings.ShouldHaveSingleItem();
        delisted.VenueSymbol.ShouldBe("RECONCILED-110-C");
        delisted.DelistedAt.ShouldNotBeNull();
        calls[100m].VenueListings[0].DelistedAt.ShouldBeNull();
    }

    private async Task<OptionChainReconciliationSummary> ReconcileWithAsync(ListOptionChainCommand offering)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var reconciliation = new ReconcileOptionChains(
            [new SingleChainCatalog(offering)],
            services.GetRequiredService<ListOptionChain>(),
            services.GetRequiredService<IOptionContractRepository>(),
            services.GetRequiredService<IOptionContractListingNotifier>(),
            services.GetRequiredService<IInstrumentsUnitOfWork>(),
            TestClock.Current);
        return await reconciliation.ExecuteAsync(TestContext.Current.CancellationToken);
    }

    private sealed class SingleChainCatalog(ListOptionChainCommand offering) : IOptionChainCatalog
    {
        public string VenueName => "binance";

        public async IAsyncEnumerable<ListOptionChainCommand> ListAvailableChainsAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            yield return offering;
        }
    }

    [Fact]
    public async Task Listings_committed_before_a_database_freeze_are_all_published_once_it_thaws()
    {
        var listingEvents = Task.WhenAll(WaitForChainListedEventAsync("FROZEN"));
        using var created = await ClientWithScopes("instruments.write").PostAsJsonAsync(
            "/v1/option-chains",
            new { underlyingSymbol = "FROZEN", expiryDate = NextMonthExpiry, strikes = new[] { 100m } },
            TestContext.Current.CancellationToken);

        await factory.FreezeDatabaseAsync();
        await Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await factory.ThawDatabaseAsync();

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await listingEvents).ShouldHaveSingleItem().ContractCount.ShouldBe(2);
        using var afterThaw = await ClientWithScopes("instruments.read").GetAsync($"/v1/option-chains/FROZEN/{NextMonthExpiry:yyyy-MM-dd}", TestContext.Current.CancellationToken);
        afterThaw.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Listing_the_same_chain_twice_is_a_conflict()
    {
        var client = ClientWithScopes("instruments.write");
        var request = new { underlyingSymbol = "TWICE", expiryDate = NextMonthExpiry, strikes = new[] { 100m } };
        using var first = await client.PostAsJsonAsync("/v1/option-chains", request, TestContext.Current.CancellationToken);

        using var second = await client.PostAsJsonAsync("/v1/option-chains", request, TestContext.Current.CancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Invalid_chain_is_a_validation_problem()
    {
        using var response = await ClientWithScopes("instruments.write").PostAsJsonAsync(
            "/v1/option-chains",
            new { underlyingSymbol = "INVALID", expiryDate = NextMonthExpiry, strikes = new[] { -1m } },
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    private async Task<OptionChainListed> WaitForChainListedEventAsync(string underlyingSymbol)
    {
        var transport = new NatsMessageTransport(factory.MessagingConnection!, Options.Create(new NatsTransportOptions()));
        var serializer = new JsonMessageSerializer([InstrumentsMessagesJsonContext.Default]);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var subscription = new Subscription(InstrumentsTopics.OptionChainListed, $"integration-{Guid.NewGuid():N}", ConsumptionMode.Competing);
        await foreach (var incoming in transport.ReceiveAsync(subscription, timeout.Token))
        {
            await incoming.AcknowledgeAsync(timeout.Token);
            var listed = serializer.Deserialize<OptionChainListed>(incoming.Payload);
            if (listed.UnderlyingSymbol == underlyingSymbol)
            {
                return listed;
            }
        }

        throw new InvalidOperationException("No listing event received.");
    }
}
