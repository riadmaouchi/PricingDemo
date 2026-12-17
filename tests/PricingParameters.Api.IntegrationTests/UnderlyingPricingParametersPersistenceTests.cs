using System.Net;
using System.Net.Http.Headers;
using Npgsql;
using PricingParameters.Contracts;

namespace PricingParameters.Api.IntegrationTests;

public sealed class UnderlyingPricingParametersPersistenceTests(PricingParametersApiFactory factory) : IClassFixture<PricingParametersApiFactory>, IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private HttpClient TraderWithScopes(params string[] scopes)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    [Fact]
    public async Task Defined_parameters_are_stored_and_read_back_with_their_version()
    {
        var trader = TraderWithScopes("pricing-parameters.write", "pricing-parameters.read");

        using var defined = await trader.PutAsJsonAsync("/v1/underlying-pricing-parameters/BTC", new { volatility = 0.55, riskFreeRate = 0.04, dividendYield = 0.0, expectedVersion = (long?)null }, TestContext.Current.CancellationToken);
        var stored = await trader.GetFromJsonAsync<UnderlyingPricingParametersDescription>("/v1/underlying-pricing-parameters/BTC", TestContext.Current.CancellationToken);

        defined.StatusCode.ShouldBe(HttpStatusCode.OK);
        stored.ShouldNotBeNull().Version.ShouldBe(1);
        stored.Volatility.ShouldBe(0.55);
    }

    [Fact]
    public async Task Concurrent_revisions_from_the_same_version_let_exactly_one_trader_win()
    {
        var trader = TraderWithScopes("pricing-parameters.write", "pricing-parameters.read");
        using var defined = await trader.PutAsJsonAsync("/v1/underlying-pricing-parameters/ETH", new { volatility = 0.7, riskFreeRate = 0.04, dividendYield = 0.0, expectedVersion = (long?)null }, TestContext.Current.CancellationToken);

        var revisions = await Task.WhenAll(Enumerable.Range(0, 8).Select(attempt =>
            TraderWithScopes("pricing-parameters.write").PutAsJsonAsync(
                "/v1/underlying-pricing-parameters/ETH",
                new { volatility = 0.7 + ((attempt + 1) / 1000.0), riskFreeRate = 0.04, dividendYield = 0.0, expectedVersion = 1L },
                TestContext.Current.CancellationToken)));

        revisions.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        revisions.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(7);
        var stored = await trader.GetFromJsonAsync<UnderlyingPricingParametersDescription>("/v1/underlying-pricing-parameters/ETH", TestContext.Current.CancellationToken);
        stored.ShouldNotBeNull().Version.ShouldBe(2);
        foreach (var revision in revisions)
        {
            revision.Dispose();
        }
    }

    [Fact]
    public async Task Concurrent_first_definitions_of_the_same_underlying_let_exactly_one_trader_win()
    {
        var revisions = await Task.WhenAll(Enumerable.Range(0, 6).Select(attempt =>
            TraderWithScopes("pricing-parameters.write").PutAsJsonAsync(
                "/v1/underlying-pricing-parameters/SOL",
                new { volatility = 0.8 + (attempt / 100.0), riskFreeRate = 0.04, dividendYield = 0.0, expectedVersion = (long?)null },
                TestContext.Current.CancellationToken)));

        revisions.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        revisions.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(5);
        foreach (var revision in revisions)
        {
            revision.Dispose();
        }
    }

    [Fact]
    public async Task Every_change_is_recorded_in_the_outbox_in_the_same_transaction()
    {
        var trader = TraderWithScopes("pricing-parameters.write");
        using var defined = await trader.PutAsJsonAsync("/v1/underlying-pricing-parameters/XRP", new { volatility = 0.9, riskFreeRate = 0.04, dividendYield = 0.0, expectedVersion = (long?)null }, TestContext.Current.CancellationToken);
        using var revised = await trader.PutAsJsonAsync("/v1/underlying-pricing-parameters/XRP", new { volatility = 0.85, riskFreeRate = 0.04, dividendYield = 0.0, expectedVersion = 1L }, TestContext.Current.CancellationToken);

        await using var connection = new NpgsqlConnection(factory.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pricing_parameters.outbox_messages WHERE message_key = 'XRP'", connection);

        ((long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(2);
    }
}
