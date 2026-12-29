using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed record AuditedNetwork(TokenNetwork? Network, NetworkAudit Audit);

public sealed class AuditTheNetwork(IMovementsForTheNetwork movements, ITokenNetwork? tokenNetwork = null)
{
    public async Task<AuditedNetwork?> AuditAsync(CancellationToken cancellationToken)
    {
        if (tokenNetwork is null)
        {
            return null;
        }

        try
        {
            if (await tokenNetwork.FindAsync(cancellationToken) is not { } network)
            {
                return new AuditedNetwork(null, NetworkAudit.NothingRecordedYet);
            }

            var before = await movements.ReadBookAsync(network, cancellationToken);
            var holdings = await tokenNetwork.ReadHoldingsAsync(network, [.. before.Holdings.Select(holding => holding.AccountId)], cancellationToken);
            return new AuditedNetwork(network, NetworkAudit.Of(before, holdings, await movements.ReadBookAsync(network, cancellationToken)));
        }
        catch (TokenNetworkUnavailableException)
        {
            return new AuditedNetwork(null, NetworkAudit.Unreachable);
        }
    }
}
