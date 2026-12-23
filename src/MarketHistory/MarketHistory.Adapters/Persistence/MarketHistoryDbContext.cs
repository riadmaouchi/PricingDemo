using Microsoft.EntityFrameworkCore;

namespace MarketHistory.Adapters.Persistence;

public sealed class MarketHistoryDbContext(DbContextOptions<MarketHistoryDbContext> options) : DbContext(options)
{
    public DbSet<SpotTickRecord> SpotTicks => Set<SpotTickRecord>();

    public DbSet<OptionQuoteRecord> OptionQuotes => Set<OptionQuoteRecord>();

    public DbSet<TradedSecondRecord> TradedSeconds => Set<TradedSecondRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(MarketHistoryDatabaseSchema.Name);
        modelBuilder.Entity<SpotTickRecord>(entity =>
        {
            entity.ToTable(MarketHistoryDatabaseSchema.SpotTicks);
            entity.HasKey(tick => new { tick.UnderlyingSymbol, tick.Venue, tick.QuotedAt });
            entity.Property(tick => tick.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(tick => tick.Venue).HasColumnName("venue").HasMaxLength(32);
            entity.Property(tick => tick.Price).HasColumnName("price").HasPrecision(28, 10);
            entity.Property(tick => tick.QuotedAt).HasColumnName("quoted_at");
        });
        modelBuilder.Entity<OptionQuoteRecord>(entity =>
        {
            entity.ToTable(MarketHistoryDatabaseSchema.OptionQuotes);
            entity.HasKey(quote => new { quote.Venue, quote.VenueSymbol, quote.SampledAt });
            entity.Property(quote => quote.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(quote => quote.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(quote => quote.Venue).HasColumnName("venue").HasMaxLength(32);
            entity.Property(quote => quote.VenueSymbol).HasColumnName("venue_symbol").HasMaxLength(64);
            entity.Property(quote => quote.Strike).HasColumnName("strike").HasPrecision(28, 10);
            entity.Property(quote => quote.Right).HasColumnName("right").HasMaxLength(4);
            entity.Property(quote => quote.BidPrice).HasColumnName("bid_price").HasPrecision(28, 10);
            entity.Property(quote => quote.AskPrice).HasColumnName("ask_price").HasPrecision(28, 10);
            entity.Property(quote => quote.MarkPrice).HasColumnName("mark_price").HasPrecision(28, 10);
            entity.Property(quote => quote.MarkImpliedVolatility).HasColumnName("mark_implied_volatility");
            entity.Property(quote => quote.SampledAt).HasColumnName("sampled_at");
            entity.Property(quote => quote.BidAmount).HasColumnName("bid_amount").HasPrecision(28, 10);
            entity.Property(quote => quote.AskAmount).HasColumnName("ask_amount").HasPrecision(28, 10);
            entity.Property(quote => quote.ForwardPrice).HasColumnName("forward_price").HasPrecision(28, 10);
            entity.Property(quote => quote.ForwardIndexPrice).HasColumnName("forward_index_price").HasPrecision(28, 10);
            entity.Property(quote => quote.IsForwardFuturesPrice).HasColumnName("is_forward_futures_price");
            entity.HasIndex(quote => new { quote.UnderlyingSymbol, quote.ExpiryDate, quote.SampledAt });
        });
        modelBuilder.Entity<TradedSecondRecord>(entity =>
        {
            entity.ToTable(MarketHistoryDatabaseSchema.TradedSeconds);
            entity.HasKey(second => new { second.UnderlyingSymbol, second.Venue, second.StartsAt });
            entity.Property(second => second.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(second => second.Venue).HasColumnName("venue").HasMaxLength(32);
            entity.Property(second => second.StartsAt).HasColumnName("starts_at");
            entity.Property(second => second.Volume).HasColumnName("volume").HasPrecision(28, 10);
            entity.Property(second => second.Low).HasColumnName("low").HasPrecision(28, 10);
            entity.Property(second => second.High).HasColumnName("high").HasPrecision(28, 10);
            entity.Property(second => second.VolumeWeightedPrice).HasColumnName("volume_weighted_price").HasPrecision(28, 10);
            entity.Property(second => second.TradeCount).HasColumnName("trade_count");
        });
    }
}
