using Microsoft.EntityFrameworkCore;

namespace TokenLedger.Adapters.Persistence;

public sealed class TokenLedgerDbContext(DbContextOptions<TokenLedgerDbContext> options) : DbContext(options)
{
    public DbSet<TokenAccountRecord> Accounts => Set<TokenAccountRecord>();

    public DbSet<TokenReserveRecord> Reserves => Set<TokenReserveRecord>();

    public DbSet<TokenMovementRecord> Movements => Set<TokenMovementRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(TokenLedgerDatabaseSchema.Name);
        modelBuilder.Entity<TokenAccountRecord>(entity =>
        {
            entity.ToTable("token_accounts", table =>
            {
                table.HasCheckConstraint("ck_token_accounts_balance", "balance >= 0");
                table.HasCheckConstraint("ck_token_accounts_dollars_awaiting_issuance", "dollars_awaiting_issuance >= 0");
            });
            entity.HasKey(account => account.AccountId);
            entity.Property(account => account.AccountId).HasColumnName("account_id").HasMaxLength(200);
            entity.Property(account => account.Balance).HasColumnName("balance").HasPrecision(28, 6);
            entity.Property(account => account.DollarsAwaitingIssuance).HasColumnName("dollars_awaiting_issuance").HasPrecision(28, 6);
        });
        modelBuilder.Entity<TokenReserveRecord>(entity =>
        {
            entity.ToTable("token_reserve", table =>
            {
                table.HasCheckConstraint("ck_token_reserve_backed", "tokens_in_circulation <= dollars");
                table.HasCheckConstraint("ck_token_reserve_only_one", $"reserve_id = {TokenReserveRecord.OnlyReserveId}");
            });
            entity.HasKey(reserve => reserve.ReserveId);
            entity.Property(reserve => reserve.ReserveId).HasColumnName("reserve_id").ValueGeneratedNever();
            entity.Property(reserve => reserve.Dollars).HasColumnName("dollars").HasPrecision(28, 6);
            entity.Property(reserve => reserve.TokensInCirculation).HasColumnName("tokens_in_circulation").HasPrecision(28, 6);
        });
        modelBuilder.Entity<TokenMovementRecord>(entity =>
        {
            entity.ToTable("token_movements", table => table.HasCheckConstraint("ck_token_movements_amount", "amount > 0"));
            entity.HasKey(movement => movement.MovementId);
            entity.Property(movement => movement.MovementId).HasColumnName("movement_id").ValueGeneratedNever();
            entity.Property(movement => movement.Sequence).HasColumnName("sequence").UseIdentityAlwaysColumn();
            entity.Property(movement => movement.Kind).HasColumnName("kind").HasMaxLength(16);
            entity.Property(movement => movement.FromAccount).HasColumnName("from_account").HasMaxLength(200);
            entity.Property(movement => movement.ToAccount).HasColumnName("to_account").HasMaxLength(200);
            entity.Property(movement => movement.Amount).HasColumnName("amount").HasPrecision(28, 6);
            entity.Property(movement => movement.RequestedBy).HasColumnName("requested_by").HasMaxLength(200);
            entity.Property(movement => movement.RequestedAt).HasColumnName("requested_at");
            entity.Property(movement => movement.Reference).HasColumnName("reference").HasMaxLength(200);
            entity.HasIndex(movement => new { movement.FromAccount, movement.Sequence });
            entity.HasIndex(movement => new { movement.ToAccount, movement.Sequence });
        });
    }
}
