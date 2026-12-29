using System.Data;
using Microsoft.EntityFrameworkCore;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkMovementsForTheNetwork(TokenLedgerDbContext context) : IMovementsForTheNetwork
{
    private const string MovementOfDollarsOnly = nameof(MovementKind.Deposit);

    public async Task<IReadOnlyList<TokenMovement>> ListWaitingAsync(TokenNetwork network, int count, CancellationToken cancellationToken) =>
        [.. (await WaitingFor(network.Key).OrderBy(movement => movement.Sequence).Take(count).ToListAsync(cancellationToken)).Select(record => record.ToMovement())];

    public Task MarkRecordedAsync(TokenNetwork network, IReadOnlyList<TokenMovement> movements, string transaction, CancellationToken cancellationToken)
    {
        Guid[] recorded = [.. movements.Select(movement => movement.MovementId)];
        return context.Movements
            .Where(movement => recorded.Contains(movement.MovementId))
            .ExecuteUpdateAsync(movement => movement.SetProperty(record => record.Network, network.Key).SetProperty(record => record.NetworkTransaction, transaction), cancellationToken);
    }

    public Task<LedgerBook> ReadBookAsync(TokenNetwork network, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            await using var snapshot = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
            return new LedgerBook(
                await context.Reserves.AsNoTracking().SumAsync(reserve => reserve.TokensInCirculation, token),
                await context.Accounts.AsNoTracking().OrderBy(account => account.AccountId).Select(account => new AccountHolding(account.AccountId, account.Balance, account.Pledged)).ToListAsync(token),
                await WaitingFor(network.Key).CountAsync(token),
                await context.Movements.AsNoTracking().MaxAsync(movement => (long?)movement.Sequence, token) ?? 0L);
        }, cancellationToken);

    private IQueryable<TokenMovementRecord> WaitingFor(string network) =>
        context.Movements.AsNoTracking().Where(movement => movement.Kind != MovementOfDollarsOnly && (movement.Network == null || string.Compare(movement.Network, network) < 0 || string.Compare(movement.Network, network) > 0));
}
