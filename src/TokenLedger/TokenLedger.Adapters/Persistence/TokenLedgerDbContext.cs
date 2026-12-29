using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;

namespace TokenLedger.Adapters.Persistence;

public sealed class TokenLedgerDbContext(DbContextOptions<TokenLedgerDbContext> options) : DbContext(options)
{
    public DbSet<TokenAccountRecord> Accounts => Set<TokenAccountRecord>();

    public DbSet<IssuanceRequestRecord> IssuanceRequests => Set<IssuanceRequestRecord>();

    public DbSet<TokenReserveRecord> Reserves => Set<TokenReserveRecord>();

    public DbSet<TokenMovementRecord> Movements => Set<TokenMovementRecord>();

    public DbSet<TradeSettlementRecord> Settlements => Set<TradeSettlementRecord>();

    public DbSet<OptionHoldingRecord> Holdings => Set<OptionHoldingRecord>();

    public DbSet<DeliveryPriceRecord> DeliveryPrices => Set<DeliveryPriceRecord>();

    public DbSet<MarginCallRecord> MarginCalls => Set<MarginCallRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(TokenLedgerDatabaseSchema.Name);
        modelBuilder.MapOutboxMessages();
        modelBuilder.Entity<TokenAccountRecord>(entity =>
        {
            entity.ToTable("token_accounts", table =>
            {
                table.HasCheckConstraint("ck_token_accounts_balance", "balance >= 0");
                table.HasCheckConstraint("ck_token_accounts_dollars_awaiting_issuance", "dollars_awaiting_issuance >= 0");
                table.HasCheckConstraint("ck_token_accounts_pledged", "pledged >= 0");
            });
            entity.HasKey(account => account.AccountId);
            entity.Property(account => account.AccountId).HasColumnName("account_id").HasMaxLength(200);
            entity.Property(account => account.Balance).HasColumnName("balance").HasPrecision(28, 6);
            entity.Property(account => account.DollarsAwaitingIssuance).HasColumnName("dollars_awaiting_issuance").HasPrecision(28, 6);
            entity.Property(account => account.Pledged).HasColumnName("pledged").HasPrecision(28, 6).HasDefaultValue(0m);
            entity.Property(account => account.FreezeReason).HasColumnName("freeze_reason").HasMaxLength(200);
            entity.Property(account => account.FrozenBy).HasColumnName("frozen_by").HasMaxLength(200);
            entity.Property(account => account.FrozenBySubject).HasColumnName("frozen_by_subject").HasMaxLength(200);
            entity.Property(account => account.FrozenAt).HasColumnName("frozen_at");
        });
        modelBuilder.Entity<IssuanceRequestRecord>(entity =>
        {
            entity.ToTable("issuance_requests", table => table.HasCheckConstraint("ck_issuance_requests_amount", "amount > 0"));
            entity.HasKey(request => request.MovementId);
            entity.Property(request => request.MovementId).HasColumnName("movement_id").ValueGeneratedNever();
            entity.Property(request => request.AccountId).HasColumnName("account_id").HasMaxLength(200);
            entity.Property(request => request.Amount).HasColumnName("amount").HasPrecision(28, 6);
            entity.Property(request => request.RequestedBy).HasColumnName("requested_by").HasMaxLength(200);
            entity.Property(request => request.RequestedBySubject).HasColumnName("requested_by_subject").HasMaxLength(200);
            entity.Property(request => request.RequestedAt).HasColumnName("requested_at");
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
            entity.Property(movement => movement.ApprovedBy).HasColumnName("approved_by").HasMaxLength(200);
            entity.Property(movement => movement.Network).HasColumnName("network").HasMaxLength(200);
            entity.Property(movement => movement.NetworkTransaction).HasColumnName("network_transaction").HasMaxLength(66);
            entity.HasIndex(movement => new { movement.FromAccount, movement.Sequence });
            entity.HasIndex(movement => new { movement.ToAccount, movement.Sequence });
            entity.HasIndex(movement => new { movement.Network, movement.Sequence }).HasFilter("kind <> 'Deposit'").HasDatabaseName("ix_token_movements_by_network");
        });

        modelBuilder.Entity<TradeSettlementRecord>(entity =>
        {
            entity.ToTable("trade_settlements", table =>
            {
                table.HasCheckConstraint("ck_trade_settlements_premium", "premium >= 0");
                table.HasCheckConstraint("ck_trade_settlements_quantity", "quantity > 0");
            });
            entity.HasKey(settlement => settlement.TradeId);
            entity.Property(settlement => settlement.TradeId).HasColumnName("trade_id").ValueGeneratedNever();
            entity.Property(settlement => settlement.Buyer).HasColumnName("buyer").HasMaxLength(200);
            entity.Property(settlement => settlement.Seller).HasColumnName("seller").HasMaxLength(200);
            entity.Property(settlement => settlement.OptionId).HasColumnName("option_id");
            entity.Property(settlement => settlement.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(settlement => settlement.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(settlement => settlement.Strike).HasColumnName("strike").HasPrecision(28, 10);
            entity.Property(settlement => settlement.OptionRight).HasColumnName("option_right").HasMaxLength(8);
            entity.Property(settlement => settlement.Quantity).HasColumnName("quantity").HasPrecision(28, 10);
            entity.Property(settlement => settlement.Premium).HasColumnName("premium").HasPrecision(28, 6);
            entity.Property(settlement => settlement.TradedAt).HasColumnName("traded_at");
            entity.Property(settlement => settlement.SettledAt).HasColumnName("settled_at");
            entity.HasIndex(settlement => settlement.TradedAt).HasFilter("settled_at IS NULL").HasDatabaseName("ix_trade_settlements_awaiting");
            entity.HasIndex(settlement => new { settlement.Buyer, settlement.TradedAt });
            entity.HasIndex(settlement => new { settlement.Seller, settlement.TradedAt });
        });
        modelBuilder.Entity<OptionHoldingRecord>(entity =>
        {
            entity.ToTable("option_holdings");
            entity.HasKey(holding => new { holding.AccountId, holding.OptionId });
            entity.HasIndex(holding => holding.ExpiryDate).HasFilter("quantity <> 0").HasDatabaseName("ix_option_holdings_open");
            entity.Property(holding => holding.AccountId).HasColumnName("account_id").HasMaxLength(200);
            entity.Property(holding => holding.OptionId).HasColumnName("option_id");
            entity.Property(holding => holding.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(holding => holding.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(holding => holding.Strike).HasColumnName("strike").HasPrecision(28, 10);
            entity.Property(holding => holding.OptionRight).HasColumnName("option_right").HasMaxLength(8);
            entity.Property(holding => holding.Quantity).HasColumnName("quantity").HasPrecision(28, 10);
        });
        modelBuilder.Entity<DeliveryPriceRecord>(entity =>
        {
            entity.ToTable("delivery_prices", table => table.HasCheckConstraint("ck_delivery_prices_price", "price > 0"));
            entity.HasKey(delivery => new { delivery.UnderlyingSymbol, delivery.ExpiryDate });
            entity.Property(delivery => delivery.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(delivery => delivery.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(delivery => delivery.Price).HasColumnName("price").HasPrecision(28, 10);
        });
        modelBuilder.Entity<MarginCallRecord>(entity =>
        {
            entity.ToTable("margin_calls", table => table.HasCheckConstraint("ck_margin_calls_tokens_missing", "tokens_missing > 0"));
            entity.HasKey(call => call.CallId);
            entity.Property(call => call.CallId).HasColumnName("call_id").UseIdentityAlwaysColumn();
            entity.Property(call => call.AccountId).HasColumnName("account_id").HasMaxLength(200);
            entity.Property(call => call.TokensMissing).HasColumnName("tokens_missing").HasPrecision(28, 6);
            entity.Property(call => call.CalledAt).HasColumnName("called_at");
            entity.Property(call => call.MetAt).HasColumnName("met_at");
            entity.HasIndex(call => call.AccountId).IsUnique().HasFilter("met_at IS NULL").HasDatabaseName("ix_margin_calls_open");
            entity.HasIndex(call => new { call.AccountId, call.CalledAt });
        });
    }
}
