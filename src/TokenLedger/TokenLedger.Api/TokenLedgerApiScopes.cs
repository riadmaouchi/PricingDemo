using HttpApiConventions;

namespace TokenLedger.Api;

public static class TokenLedgerApiScopes
{
    public static readonly ApiScope Read = new("token-ledger.read", "Read the token accounts, their movements and the audit of the reserve.");

    public static readonly ApiScope ReadOwn = new("token-ledger.read-own", "Read the token account of the signed-in client: balance, collateral, movements and settlements, never who recorded them.") { IsOpenToClients = true };

    public static readonly ApiScope Move = new("token-ledger.move", "Record deposits, issuances, transfers and redemptions of the token.");

    public static readonly IReadOnlyList<ApiScope> All = [Read, ReadOwn, Move];
}
