using System;
using MarketNews.Adapters.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MarketNews.Adapters.Persistence.Migrations;

[DbContext(typeof(MarketNewsDbContext))]
partial class MarketNewsDbContextModelSnapshot : ModelSnapshot
{
    public override string LastMigrationId => "20261224083536_InitialSchema";

    protected override void BuildModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("market_news")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("MarketNews.Adapters.Persistence.EconomicEventRecord", b =>
            {
                b.Property<string>("Source")
                    .HasMaxLength(64)
                    .HasColumnType("character varying(64)")
                    .HasColumnName("source");

                b.Property<string>("Kind")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("kind");

                b.Property<DateTimeOffset>("ScheduledAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("scheduled_at");

                b.HasKey("Source", "Kind", "ScheduledAt");

                b.HasIndex("ScheduledAt");

                b.ToTable("economic_events", "market_news");
            });

        modelBuilder.Entity("MarketNews.Adapters.Persistence.SourceReadingRecord", b =>
            {
                b.Property<string>("Source")
                    .HasMaxLength(64)
                    .HasColumnType("character varying(64)")
                    .HasColumnName("source");

                b.Property<DateTimeOffset>("ReadAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("read_at");

                b.HasKey("Source");

                b.ToTable("source_readings", "market_news");
            });

        modelBuilder.Entity("MarketNews.Adapters.Persistence.VenueAnnouncementRecord", b =>
            {
                b.Property<string>("Venue")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("venue");

                b.Property<string>("SourceId")
                    .HasColumnType("text")
                    .HasColumnName("source_id");

                b.Property<string>("Kind")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("kind");

                b.Property<string>("Link")
                    .HasColumnType("text")
                    .HasColumnName("link");

                b.Property<DateTimeOffset>("PublishedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("published_at");

                b.Property<string>("Title")
                    .IsRequired()
                    .HasMaxLength(300)
                    .HasColumnType("character varying(300)")
                    .HasColumnName("title");

                b.HasKey("Venue", "SourceId");

                b.HasIndex("PublishedAt");

                b.ToTable("venue_announcements", "market_news");
            });
#pragma warning restore 612, 618
    }
}
