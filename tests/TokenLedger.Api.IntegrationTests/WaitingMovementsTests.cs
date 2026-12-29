using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TokenLedger.Adapters.Persistence;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class WaitingMovementsTests(TokenLedgerApiFactory factory) : IClassFixture<TokenLedgerApiFactory>, IAsyncLifetime
{
    private const int MovementsAlreadyCopied = 20_000;
    private static readonly TokenNetwork Current = new("Anvil", 31_337, "0x5FbDB2315678afecb367f032d93F642f64180aa3", "0xgenesis-m");
    private static readonly TokenNetwork Earlier = Current with { Genesis = "0xgenesis-a" };
    private static readonly TokenNetwork Later = Current with { Genesis = "0xgenesis-z" };

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Movements_not_yet_on_the_network_are_found_in_order_without_reading_those_already_copied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TokenLedgerDbContext>();
        var movements = scope.ServiceProvider.GetRequiredService<IMovementsForTheNetwork>();
        await context.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await AddMovementsAsync(context, "copied", "Transfer", Current.Key, MovementsAlreadyCopied);
        await AddMovementsAsync(context, "never copied", "Transfer", null, 1);
        await AddMovementsAsync(context, "on a later network", "Transfer", Later.Key, 1);
        await AddMovementsAsync(context, "on an earlier network", "Transfer", Earlier.Key, 1);
        await AddMovementsAsync(context, "dollars only", "Deposit", null, 1);
        await context.Database.ExecuteSqlRawAsync("ANALYZE token_ledger.token_movements", TestContext.Current.CancellationToken);
        var readBefore = await RowsReadOneByOneAsync(context);

        var waiting = await movements.ListWaitingAsync(Current, RecordOnTheNetwork.MovementsPerTransaction, TestContext.Current.CancellationToken);

        waiting.Select(movement => movement.Origin.Reference).ShouldBe(["never copied", "on a later network", "on an earlier network"]);
        (await RowsReadOneByOneAsync(context) - readBefore).ShouldBe(0);
    }

    private static Task<int> AddMovementsAsync(TokenLedgerDbContext context, string reference, string kind, string? network, int count) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO token_ledger.token_movements (movement_id, kind, from_account, to_account, amount, requested_by, requested_at, reference, network)
            SELECT gen_random_uuid(), {kind}, 'client-1', 'desk', 1, 'trader', now(), {reference}, {network}::varchar FROM generate_series(1, {count})
            """,
            TestContext.Current.CancellationToken);

    private static async Task<long> RowsReadOneByOneAsync(TokenLedgerDbContext context)
    {
        await context.Database.ExecuteSqlRawAsync("SELECT pg_stat_force_next_flush()", TestContext.Current.CancellationToken);
        return await context.Database
            .SqlQuery<long>($"SELECT seq_tup_read AS \"Value\" FROM pg_stat_user_tables WHERE schemaname = 'token_ledger' AND relname = 'token_movements'")
            .SingleAsync(TestContext.Current.CancellationToken);
    }
}
