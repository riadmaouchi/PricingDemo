using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using PricingParameters.Entities;

namespace PricingParameters.Adapters.Persistence;

public sealed class PricingParametersDbContext(DbContextOptions<PricingParametersDbContext> options) : DbContext(options)
{
    public DbSet<UnderlyingPricingParameters> UnderlyingPricingParameters => Set<UnderlyingPricingParameters>();

    public DbSet<PricingParametersRevision> Revisions => Set<PricingParametersRevision>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(PricingParametersDatabaseSchema.Name);
        modelBuilder.Entity<UnderlyingPricingParameters>(entity =>
        {
            entity.ToTable("underlying_pricing_parameters");
            entity.HasKey(parameters => parameters.UnderlyingSymbol);
            entity.Property(parameters => parameters.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(parameters => parameters.Volatility).HasColumnName("volatility");
            entity.Property(parameters => parameters.RiskFreeRate).HasColumnName("risk_free_rate");
            entity.Property(parameters => parameters.DividendYield).HasColumnName("dividend_yield");
            entity.Property(parameters => parameters.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(parameters => parameters.UpdatedAt).HasColumnName("updated_at");
            entity.Property(parameters => parameters.ForcesVolatility).HasColumnName("forces_volatility").HasDefaultValue(false);
            entity.Property(parameters => parameters.ForcesCarry).HasColumnName("forces_carry").HasDefaultValue(false);
            entity.Property(parameters => parameters.Origin).HasColumnName("origin").HasConversion<string>().HasMaxLength(16).HasDefaultValue(PricingParametersOrigin.Trader);
            entity.Property(parameters => parameters.ChangedBy).HasColumnName("changed_by").HasMaxLength(PricingParametersAuthor.MaximumNameLength).HasDefaultValue("unattributed");
            entity.Property(parameters => parameters.ExpiryHolds)
                .HasColumnName("expiry_holds")
                .HasColumnType("jsonb")
                .HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(ExpiryHoldsColumn.Converter, ExpiryHoldsColumn.Comparer);
            entity.Ignore(parameters => parameters.Hold);
            entity.Ignore(parameters => parameters.LatestRevision);
            entity.Ignore(parameters => parameters.ChangeReason);
            entity.Ignore(parameters => parameters.WasLargeChange);
        });
        modelBuilder.Entity<PricingParametersRevision>(entity =>
        {
            entity.ToTable("underlying_pricing_parameters_revisions");
            entity.HasKey(revision => new { revision.UnderlyingSymbol, revision.Version });
            entity.Property(revision => revision.UnderlyingSymbol).HasColumnName("underlying_symbol").HasMaxLength(32);
            entity.Property(revision => revision.Version).HasColumnName("version");
            entity.Property(revision => revision.Volatility).HasColumnName("volatility");
            entity.Property(revision => revision.RiskFreeRate).HasColumnName("risk_free_rate");
            entity.Property(revision => revision.DividendYield).HasColumnName("dividend_yield");
            entity.Property(revision => revision.ForcesVolatility).HasColumnName("forces_volatility");
            entity.Property(revision => revision.ForcesCarry).HasColumnName("forces_carry");
            entity.Property(revision => revision.Origin).HasColumnName("origin").HasConversion<string>().HasMaxLength(16);
            entity.Property(revision => revision.ChangedBy).HasColumnName("changed_by").HasMaxLength(PricingParametersAuthor.MaximumNameLength);
            entity.Property(revision => revision.ChangedAt).HasColumnName("changed_at");
            entity.Property(revision => revision.Reason).HasColumnName("reason").HasMaxLength(PricingParametersChangePolicy.MaximumReasonLength);
        });
        modelBuilder.MapOutboxMessages();
    }
}
