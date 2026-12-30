using Microsoft.EntityFrameworkCore;

namespace RequestHistory.Adapters.Persistence;

public sealed class RequestHistoryDbContext(DbContextOptions<RequestHistoryDbContext> options) : DbContext(options)
{
    public DbSet<ArchivedRequestRecord> ArchivedRequests => Set<ArchivedRequestRecord>();

    public DbSet<DeskDecisionRecord> DeskDecisions => Set<DeskDecisionRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(RequestHistoryDatabaseSchema.Name);
        modelBuilder.Entity<ArchivedRequestRecord>(entity =>
        {
            entity.ToTable("archived_requests");
            entity.HasKey(request => request.RequestId);
            entity.Property(request => request.RequestId).HasColumnName("request_id");
            entity.Property(request => request.ClientId).HasColumnName("client_id").HasMaxLength(256);
            entity.Property(request => request.StrategyName).HasColumnName("strategy_name").HasMaxLength(64);
            entity.Property(request => request.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(request => request.Quantity).HasColumnName("quantity").HasPrecision(28, 10);
            entity.Property(request => request.RequestedAt).HasColumnName("requested_at");
            entity.Property(request => request.SettledAt).HasColumnName("settled_at");
            entity.Property(request => request.Outcome).HasColumnName("outcome").HasMaxLength(16);
            entity.Property(request => request.TradeId).HasColumnName("trade_id");
            entity.Property(request => request.TradeSide).HasColumnName("trade_side").HasMaxLength(4);
            entity.Property(request => request.TradePrice).HasColumnName("trade_price").HasPrecision(28, 10);
            entity.Property(request => request.ScreenMidAtTrade).HasColumnName("screen_mid_at_trade").HasPrecision(28, 10);
            entity.Property(request => request.DeskDollarDeltaPerPackage).HasColumnName("desk_dollar_delta_per_package").HasPrecision(28, 10);
            entity.Property(request => request.LastBid).HasColumnName("last_bid").HasPrecision(28, 10);
            entity.Property(request => request.LastAsk).HasColumnName("last_ask").HasPrecision(28, 10);
            entity.Property(request => request.RejectionReason).HasColumnName("rejection_reason").HasMaxLength(200);
            entity.Property(request => request.Legs).HasColumnName("legs").HasColumnType("jsonb");
            entity.Property(request => request.Decisions).HasColumnName("decisions").HasColumnType("jsonb");
            entity.Property(request => request.MarkOuts).HasColumnName("mark_outs").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
            entity.HasIndex(request => new { request.ClientId, request.SettledAt });
            entity.HasIndex(request => new { request.UnderlyingSymbol, request.SettledAt });
            entity.HasIndex(request => request.SettledAt);
        });
        modelBuilder.Entity<DeskDecisionRecord>(entity =>
        {
            entity.ToTable("desk_decisions");
            entity.HasKey(decision => decision.DecisionId);
            entity.Property(decision => decision.DecisionId).HasColumnName("decision_id").ValueGeneratedNever();
            entity.Property(decision => decision.DecidedAt).HasColumnName("decided_at");
            entity.Property(decision => decision.DecidedBy).HasColumnName("decided_by");
            entity.Property(decision => decision.Kind).HasColumnName("kind");
            entity.Property(decision => decision.UnderlyingSymbol).HasColumnName("underlying_symbol");
            entity.Property(decision => decision.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(decision => decision.Before).HasColumnName("before");
            entity.Property(decision => decision.After).HasColumnName("after");
            entity.Property(decision => decision.Reason).HasColumnName("reason");
            entity.HasIndex(decision => decision.DecidedAt);
        });
    }
}
