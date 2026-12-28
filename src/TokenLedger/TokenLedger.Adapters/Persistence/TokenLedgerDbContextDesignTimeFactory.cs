using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TokenLedger.Adapters.Persistence;

public sealed class TokenLedgerDbContextDesignTimeFactory : IDesignTimeDbContextFactory<TokenLedgerDbContext>
{
    public TokenLedgerDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TokenLedgerDbContext>().UseNpgsql("Host=localhost;Database=token_ledger", TokenLedgerDatabaseSchema.ConfigureNpgsql).Options);
}
