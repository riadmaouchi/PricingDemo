using HttpApiConventions;

namespace TokenLedger.Api;

public static class TokenLedgerApiScopes
{
    public static readonly ApiScope Read = new("token-ledger.read", "Read the token accounts, their movements and the audit of the reserve.");

    public static readonly ApiScope Move = new("token-ledger.move", "Record deposits, issuances, transfers and redemptions of the token.");

    public static readonly IReadOnlyList<ApiScope> All = [Read, Move];
}
