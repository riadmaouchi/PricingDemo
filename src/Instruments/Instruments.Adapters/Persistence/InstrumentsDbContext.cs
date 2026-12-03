using Instruments.Entities;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Instruments.Adapters.Persistence;

public sealed class InstrumentsDbContext(DbContextOptions<InstrumentsDbContext> options) : DbContext(options)
{
    public DbSet<OptionContract> OptionContracts => Set<OptionContract>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(InstrumentsDatabaseSchema.Name);
        modelBuilder.Entity<OptionContract>(entity =>
        {
            entity.ToTable("option_contracts");
            entity.HasKey(contract => contract.Id);
            entity.Property(contract => contract.Id).HasColumnName("id");
            entity.Property(contract => contract.Symbol).HasColumnName("symbol").HasMaxLength(64);
            entity.Property(contract => contract.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(contract => contract.Right).HasColumnName("option_right").HasConversion<string>().HasMaxLength(8);
            entity.Property(contract => contract.Strike).HasColumnName("strike").HasPrecision(18, 6);
            entity.Property(contract => contract.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(contract => contract.ListedAt).HasColumnName("listed_at");
            entity.HasIndex(contract => contract.Symbol).IsUnique();
            entity.HasIndex(contract => new { contract.UnderlyingSymbol, contract.ExpiryDate, contract.Strike });
            entity.Navigation(contract => contract.VenueListings).UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.OwnsMany(contract => contract.VenueListings, listing =>
            {
                listing.ToTable("venue_listings");
                listing.WithOwner().HasForeignKey("option_contract_id");
                listing.Property<int>("id");
                listing.HasKey("id");
                listing.Property(venueListing => venueListing.Venue).HasColumnName("venue").HasMaxLength(32);
                listing.Property(venueListing => venueListing.VenueSymbol).HasColumnName("venue_symbol").HasMaxLength(64);
                listing.Property(venueListing => venueListing.PremiumCurrency).HasColumnName("premium_currency").HasMaxLength(16);
                listing.Property(venueListing => venueListing.ContractMultiplier).HasColumnName("contract_multiplier").HasPrecision(28, 12);
                listing.Property(venueListing => venueListing.MinimumQuantity).HasColumnName("minimum_quantity").HasPrecision(28, 12);
                listing.Property(venueListing => venueListing.TickSizes)
                    .HasColumnName("tick_sizes")
                    .HasColumnType("jsonb")
                    .HasConversion(
                        schedule => TickSizeScheduleJson.Write(schedule),
                        json => TickSizeScheduleJson.Read(json));
                listing.Property(venueListing => venueListing.DelistedAt).HasColumnName("delisted_at");
                listing.HasIndex(venueListing => new { venueListing.Venue, venueListing.VenueSymbol }).IsUnique();
            });
        });
        modelBuilder.MapOutboxMessages();
    }
}
