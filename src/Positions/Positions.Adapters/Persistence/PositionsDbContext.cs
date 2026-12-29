using Microsoft.EntityFrameworkCore;

namespace Positions.Adapters.Persistence;

public sealed class PositionsDbContext(DbContextOptions<PositionsDbContext> options) : DbContext(options)
{
    public DbSet<OptionPositionRecord> OptionPositions => Set<OptionPositionRecord>();

    public DbSet<BookedTradeRecord> BookedTrades => Set<BookedTradeRecord>();

    public DbSet<SettledTradeLegRecord> SettledTradeLegs => Set<SettledTradeLegRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(PositionsDatabaseSchema.Name);
        modelBuilder.Entity<OptionPositionRecord>(entity =>
        {
            entity.ToTable("option_positions");
            entity.HasKey(position => position.OptionId);
            entity.Property(position => position.OptionId).HasColumnName("option_id");
            entity.Property(position => position.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(position => position.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(position => position.Strike).HasColumnName("strike").HasPrecision(28, 10);
            entity.Property(position => position.Right).HasColumnName("right").HasMaxLength(4);
            entity.Property(position => position.NetQuantity).HasColumnName("net_quantity").HasPrecision(28, 10);
            entity.Property(position => position.AverageOpenPrice).HasColumnName("average_open_price").HasPrecision(28, 10);
            entity.Property(position => position.RealizedProfitAndLoss).HasColumnName("realized_profit_and_loss").HasPrecision(28, 10);
            entity.Property(position => position.TradeCount).HasColumnName("trade_count");
            entity.Property(position => position.LastTradedAt).HasColumnName("last_traded_at");
            entity.Property(position => position.Version).HasColumnName("version");
            entity.HasIndex(position => position.UnderlyingSymbol);
        });
        modelBuilder.Entity<BookedTradeRecord>(entity =>
        {
            entity.ToTable("booked_trades");
            entity.HasKey(trade => trade.TradeId);
            entity.Property(trade => trade.TradeId).HasColumnName("trade_id");
            entity.Property(trade => trade.OptionId).HasColumnName("option_id");
            entity.Property(trade => trade.DeskSide).HasColumnName("desk_side").HasMaxLength(4);
            entity.Property(trade => trade.Quantity).HasColumnName("quantity").HasPrecision(28, 10);
            entity.Property(trade => trade.Price).HasColumnName("price").HasPrecision(28, 10);
            entity.Property(trade => trade.ExecutedAt).HasColumnName("executed_at");
            entity.Property(trade => trade.RequestId).HasColumnName("request_id");
            entity.Property(trade => trade.ClientId).HasColumnName("client_id").HasMaxLength(200);
            entity.Property(trade => trade.QuoteVersion).HasColumnName("quote_version");
            entity.HasIndex(trade => trade.OptionId);
            entity.HasIndex(trade => trade.RequestId);
        });
        modelBuilder.Entity<SettledTradeLegRecord>(entity =>
        {
            entity.ToTable("settled_trade_legs");
            entity.HasKey(leg => new { leg.RequestId, leg.OptionId });
            entity.Property(leg => leg.RequestId).HasColumnName("request_id");
            entity.Property(leg => leg.OptionId).HasColumnName("option_id");
            entity.Property(leg => leg.DeskQuantity).HasColumnName("desk_quantity").HasPrecision(28, 10);
            entity.Property(leg => leg.SettledAt).HasColumnName("settled_at");
            entity.HasIndex(leg => leg.SettledAt);
        });
    }
}
