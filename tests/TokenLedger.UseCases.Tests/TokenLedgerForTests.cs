using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

internal sealed class TokenLedgerForTests : ITokenLedger
{
    public static readonly ReserveAudit Audit = new(10m, 4m, 4m, 6m, 10m, 4m);

    public List<TokenMovement> Asked { get; } = [];

    public List<decimal?> PledgesToKeep { get; } = [];

    public Dictionary<string, decimal> Pledged { get; } = [];

    public List<int> CountsRead { get; } = [];

    public Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken, decimal? pledgeToKeep = null)
    {
        Asked.Add(movement);
        PledgesToKeep.Add(pledgeToKeep);
        return Task.FromResult(MovementOutcome.Of(movement));
    }

    public List<IssuanceRequest> Requests { get; } = [];

    public List<DateTimeOffset> RequestsReadAfter { get; } = [];

    public Task<MovementOutcome> IssueWithTwoPeopleAsync(IssuanceRequest asked, CancellationToken cancellationToken)
    {
        Requests.Add(asked);
        return Task.FromResult(MovementOutcome.AwaitingApproval);
    }

    public Task<IReadOnlyList<IssuanceRequest>> ListIssuanceRequestsAsync(DateTimeOffset requestedAfter, CancellationToken cancellationToken)
    {
        RequestsReadAfter.Add(requestedAfter);
        return Task.FromResult<IReadOnlyList<IssuanceRequest>>(Requests);
    }

    public Task<TokenAccount?> FindAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Task.FromResult(accountId == "desk" ? new TokenAccount("desk", 4m, 6m) : Pledged.TryGetValue(accountId, out var pledged) ? new TokenAccount(accountId, 0m, 0m, pledged) : null);

    public Task<IReadOnlyList<TokenMovement>> ListMovementsAsync(string accountId, int count, CancellationToken cancellationToken)
    {
        CountsRead.Add(count);
        return Task.FromResult<IReadOnlyList<TokenMovement>>([.. Asked.Where(movement => movement.Accounts.Contains(accountId))]);
    }

    public Task<ReserveAudit> AuditAsync(CancellationToken cancellationToken) => Task.FromResult(Audit);
}
