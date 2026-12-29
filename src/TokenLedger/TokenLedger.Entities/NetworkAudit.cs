namespace TokenLedger.Entities;

public static class TestNetworks
{
    public static string? NameOf(long chainId) => chainId switch
    {
        31337 => "Anvil",
        84532 => "Base Sepolia",
        560048 => "Hoodi",
        11155111 => "Sepolia",
        _ => null,
    };
}

public enum NetworkAgreement
{
    Agrees,
    CatchingUp,
    Differs,
    Unreachable,
}

public sealed record AccountHolding(string AccountId, decimal Balance, decimal Pledged);

public sealed record LedgerBook(decimal TokensInCirculation, IReadOnlyList<AccountHolding> Holdings, int MovementsWaiting, long LatestMovement);

public sealed record NetworkHoldings(decimal TokensIssued, IReadOnlyList<AccountHolding> Holdings);

public sealed record NetworkAudit(NetworkAgreement Agreement, decimal? TokensOfTheLedger, decimal? TokensOnTheNetwork, int? MovementsWaiting, IReadOnlyList<string> AccountsThatDiffer)
{
    public static readonly NetworkAudit Unreachable = new(NetworkAgreement.Unreachable, null, null, null, []);

    public static readonly NetworkAudit NothingRecordedYet = new(NetworkAgreement.CatchingUp, null, null, null, []);

    public static NetworkAudit Of(LedgerBook before, NetworkHoldings network, LedgerBook after)
    {
        if (after.MovementsWaiting > 0 || before.MovementsWaiting > 0 || before.LatestMovement != after.LatestMovement)
        {
            return new(NetworkAgreement.CatchingUp, after.TokensInCirculation, network.TokensIssued, after.MovementsWaiting, []);
        }

        string[] differing = [.. after.Holdings.Except(network.Holdings).Select(holding => holding.AccountId).Order(StringComparer.Ordinal)];
        var agrees = differing.Length == 0 && after.TokensInCirculation == network.TokensIssued;
        return new(agrees ? NetworkAgreement.Agrees : NetworkAgreement.Differs, after.TokensInCirculation, network.TokensIssued, 0, differing);
    }
}
