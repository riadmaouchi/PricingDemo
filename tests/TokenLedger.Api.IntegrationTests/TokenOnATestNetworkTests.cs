using System.Net;
using System.Net.Http.Headers;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Npgsql;
using TokenLedger.Adapters.Network;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class TestNetworkForTests : IAsyncLifetime
{
    private const int NetworkPort = 8545;

    private readonly IContainer anvil = new ContainerBuilder("ghcr.io/foundry-rs/foundry:v1.7.1")
        .WithEntrypoint("anvil")
        .WithCommand("--host", "0.0.0.0", "--base-fee", "0", "--gas-price", "0", "--disable-min-priority-fee")
        .WithPortBinding(NetworkPort, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Listening on"))
        .Build();

    public Uri Address => new($"http://{anvil.Hostname}:{anvil.GetMappedPublicPort(NetworkPort)}");

    public async ValueTask InitializeAsync() => await anvil.StartAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => anvil.DisposeAsync();
}

public sealed class TokenOnATestNetworkTests(TokenLedgerApiFactory factory, TestNetworkForTests testNetwork)
    : IClassFixture<TokenLedgerApiFactory>, IClassFixture<TestNetworkForTests>, IAsyncLifetime
{
    private static readonly MovementOrigin Origin = new("trader", DateTimeOffset.UnixEpoch);

    private sealed record NetworkRead(string Agreement, string? Network, string? Contract, decimal? TokensOfTheLedger, decimal? TokensOnTheNetwork, int? MovementsWaiting, string[] AccountsThatDiffer);

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Two_pods_copy_the_ledger_once_and_the_audit_names_the_account_that_differs()
    {
        await using var firstPod = PodSigningWith("the secret of the ledger shared by its pods");
        await using var secondPod = PodSigningWith("the secret of the ledger shared by its pods");
        var teller = CallerOf(firstPod);
        _ = CallerOf(secondPod);
        await MoveAsync(teller, "deposits", new { account = "client-1", amount = 1_000m });
        await factory.IssueWithTwoPeopleAsync(teller, "client-1", 800m);
        await MoveAsync(teller, "transfers", new { fromAccount = "client-1", toAccount = "desk", amount = 300.25m });
        await MoveAsync(teller, "redemptions", new { account = "desk", amount = 100m });
        await MoveAsync(teller, "pledges", new { account = "client-1", amount = 50m });

        var copied = await AuditedAsync(teller, "Agrees");

        (copied.Network, copied.TokensOfTheLedger, copied.TokensOnTheNetwork, copied.MovementsWaiting).ShouldBe(("Anvil", 700m, 700m, 0));
        copied.Contract.ShouldNotBeNull();
        await SetBalanceBehindTheLedgerAsync("client-1", 400m);
        (await AuditedAsync(teller, "Differs")).AccountsThatDiffer.ShouldBe(["client-1"]);
    }

    [Fact]
    public async Task A_ledger_without_a_network_says_so()
    {
        (await CallerOf(factory).GetAsync("/v1/reserve/network", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_group_sent_again_moves_the_tokens_once_and_an_overdraft_moves_nothing()
    {
        var network = NetworkSigningWith("the secret of a ledger that sends its groups twice");
        (await network.FindAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
        var opened = await network.OpenAsync(TestContext.Current.CancellationToken);
        TokenMovement[] group =
        [
            TokenMovement.Issuance(Guid.NewGuid(), "client-1", 800m, Origin),
            TokenMovement.Pledge(Guid.NewGuid(), "client-1", 50.000001m, Origin),
            TokenMovement.PledgeRelease(Guid.NewGuid(), "client-1", 20m, Origin),
        ];

        await network.RecordAsync(opened, group, TestContext.Current.CancellationToken);
        await network.RecordAsync(opened, group, TestContext.Current.CancellationToken);
        await Should.ThrowAsync<TokenNetworkUnavailableException>(() =>
            network.RecordAsync(opened, [TokenMovement.Redemption(Guid.NewGuid(), "client-1", 5_000m, Origin)], TestContext.Current.CancellationToken));

        (await network.OpenAsync(TestContext.Current.CancellationToken)).ShouldBe(opened);
        var holdings = await network.ReadHoldingsAsync(opened, ["client-1", "desk"], TestContext.Current.CancellationToken);
        holdings.TokensIssued.ShouldBe(800m);
        holdings.Holdings.ShouldBe([new AccountHolding("client-1", 769.999999m, 30.000001m), new AccountHolding("desk", 0m, 0m)]);
    }

    private WebApplicationFactory<Program> PodSigningWith(string secret) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("TokenNetwork:Address", testNetwork.Address.ToString());
        builder.UseSetting("TokenNetwork:SignerSecret", secret);
    });

    private EthereumTokenNetwork NetworkSigningWith(string secret) =>
        new(new HttpClient(), Options.Create(new TokenNetworkOptions { Address = testNetwork.Address, SignerSecret = secret }));

    private async Task SetBalanceBehindTheLedgerAsync(string account, decimal balance)
    {
        await using var connection = new NpgsqlConnection(factory.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var change = new NpgsqlCommand("UPDATE token_ledger.token_accounts SET balance = @balance WHERE account_id = @account", connection);
        change.Parameters.AddWithValue("balance", balance);
        change.Parameters.AddWithValue("account", account);
        (await change.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    private static HttpClient CallerOf(WebApplicationFactory<Program> pod)
    {
        var client = pod.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor("token-ledger.read", "token-ledger.move"));
        return client;
    }

    private static async Task MoveAsync(HttpClient teller, string kind, object body) =>
        (await teller.PutAsJsonAsync($"/v1/{kind}/{Guid.NewGuid()}", body, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

    private static async Task<NetworkRead> AuditedAsync(HttpClient reader, string agreement)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        while (true)
        {
            var read = (await reader.GetFromJsonAsync<NetworkRead>("/v1/reserve/network", timeout.Token))!;
            if (read.Agreement == agreement)
            {
                return read;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }
    }
}
