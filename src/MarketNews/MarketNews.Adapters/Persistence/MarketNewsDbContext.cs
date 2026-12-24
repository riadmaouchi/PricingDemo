using MarketNews.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketNews.Adapters.Persistence;

public sealed class MarketNewsDbContext(DbContextOptions<MarketNewsDbContext> options) : DbContext(options)
{
    public DbSet<EconomicEventRecord> EconomicEvents => Set<EconomicEventRecord>();

    public DbSet<VenueAnnouncementRecord> VenueAnnouncements => Set<VenueAnnouncementRecord>();

    public DbSet<SourceReadingRecord> SourceReadings => Set<SourceReadingRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(MarketNewsDatabaseSchema.Name);
        modelBuilder.Entity<EconomicEventRecord>(entity =>
        {
            entity.ToTable("economic_events");
            entity.HasKey(planned => new { planned.Source, planned.Kind, planned.ScheduledAt });
            entity.Property(planned => planned.Source).HasColumnName("source").HasMaxLength(64);
            entity.Property(planned => planned.Kind).HasColumnName("kind").HasMaxLength(32);
            entity.Property(planned => planned.ScheduledAt).HasColumnName("scheduled_at");
            entity.HasIndex(planned => planned.ScheduledAt);
        });
        modelBuilder.Entity<VenueAnnouncementRecord>(entity =>
        {
            entity.ToTable("venue_announcements");
            entity.HasKey(announcement => new { announcement.Venue, announcement.SourceId });
            entity.Property(announcement => announcement.Venue).HasColumnName("venue").HasMaxLength(32);
            entity.Property(announcement => announcement.SourceId).HasColumnName("source_id");
            entity.Property(announcement => announcement.Kind).HasColumnName("kind").HasMaxLength(32);
            entity.Property(announcement => announcement.Title).HasColumnName("title").HasMaxLength(VenueAnnouncement.LongestTitle);
            entity.Property(announcement => announcement.Link).HasColumnName("link");
            entity.Property(announcement => announcement.PublishedAt).HasColumnName("published_at");
            entity.HasIndex(announcement => announcement.PublishedAt);
        });
        modelBuilder.Entity<SourceReadingRecord>(entity =>
        {
            entity.ToTable("source_readings");
            entity.HasKey(reading => reading.Source);
            entity.Property(reading => reading.Source).HasColumnName("source").HasMaxLength(64);
            entity.Property(reading => reading.ReadAt).HasColumnName("read_at");
        });
    }
}
