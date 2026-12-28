using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed class BrowseIssuanceRequests(ITokenLedger ledger, TimeProvider timeProvider)
{
    public Task<IReadOnlyList<IssuanceRequest>> ListOpenAsync(CancellationToken cancellationToken) =>
        ledger.ListIssuanceRequestsAsync(timeProvider.GetUtcNow() - IssuanceRequest.Lifetime, cancellationToken);
}
