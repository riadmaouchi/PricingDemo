using System;
using Instruments.Adapters.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Instruments.Adapters.Persistence.Migrations;

[DbContext(typeof(InstrumentsDbContext))]
[Migration("20261228114338_PostponedOutboxMessages")]
partial class _20261228114338_PostponedOutboxMessages
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("instruments")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("Instruments.Entities.OptionContract", b =>
            {
                b.Property<Guid>("Id")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<DateOnly>("ExpiryDate")
                    .HasColumnType("date")
                    .HasColumnName("expiry_date");

                b.Property<DateTimeOffset>("ListedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("listed_at");

                b.Property<string>("Right")
                    .IsRequired()
                    .HasMaxLength(8)
                    .HasColumnType("character varying(8)")
                    .HasColumnName("option_right");

                b.Property<decimal>("Strike")
                    .HasPrecision(18, 6)
                    .HasColumnType("numeric(18,6)")
                    .HasColumnName("strike");

                b.Property<string>("Symbol")
                    .IsRequired()
                    .HasMaxLength(64)
                    .HasColumnType("character varying(64)")
                    .HasColumnName("symbol");

                b.Property<string>("UnderlyingSymbol")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.HasKey("Id");

                b.HasIndex("Symbol")
                    .IsUnique();

                b.HasIndex("UnderlyingSymbol", "ExpiryDate", "Strike");

                b.ToTable("option_contracts", "instruments");
            });

        modelBuilder.Entity("Messaging.Outbox.OutboxMessage", b =>
            {
                b.Property<Guid>("Id")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<DateTimeOffset?>("DispatchedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("dispatched_at");

                b.Property<int>("FailedAttempts")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("integer")
                    .HasDefaultValue(0)
                    .HasColumnName("failed_attempts");

                b.Property<string>("Guarantee")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("guarantee");

                b.Property<string>("Headers")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("headers");

                b.Property<string>("MessageKey")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("message_key");

                b.Property<DateTimeOffset?>("NextAttemptAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("next_attempt_at");

                b.Property<DateTimeOffset>("OccurredAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("occurred_at");

                b.Property<byte[]>("Payload")
                    .IsRequired()
                    .HasColumnType("bytea")
                    .HasColumnName("payload");

                b.Property<string>("TopicName")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("topic_name");

                b.HasKey("Id");

                b.HasIndex("OccurredAt")
                    .HasFilter("dispatched_at IS NULL");

                b.ToTable("outbox_messages", "instruments");
            });

        modelBuilder.Entity("Instruments.Entities.OptionContract", b =>
            {
                b.OwnsMany("Instruments.Entities.VenueListing", "VenueListings", b1 =>
                    {
                        var id = b1.Property<int>("id")
                            .ValueGeneratedOnAdd()
                            .HasColumnType("integer");

                        NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(id);

                        b1.Property<decimal>("ContractMultiplier")
                            .HasPrecision(28, 12)
                            .HasColumnType("numeric(28,12)")
                            .HasColumnName("contract_multiplier");

                        b1.Property<DateTimeOffset?>("DelistedAt")
                            .HasColumnType("timestamp with time zone")
                            .HasColumnName("delisted_at");

                        b1.Property<decimal>("MinimumQuantity")
                            .HasPrecision(28, 12)
                            .HasColumnType("numeric(28,12)")
                            .HasColumnName("minimum_quantity");

                        b1.Property<string>("PremiumCurrency")
                            .IsRequired()
                            .HasMaxLength(16)
                            .HasColumnType("character varying(16)")
                            .HasColumnName("premium_currency");

                        b1.Property<string>("TickSizes")
                            .IsRequired()
                            .HasColumnType("jsonb")
                            .HasColumnName("tick_sizes");

                        b1.Property<string>("Venue")
                            .IsRequired()
                            .HasMaxLength(32)
                            .HasColumnType("character varying(32)")
                            .HasColumnName("venue");

                        b1.Property<string>("VenueSymbol")
                            .IsRequired()
                            .HasMaxLength(64)
                            .HasColumnType("character varying(64)")
                            .HasColumnName("venue_symbol");

                        b1.Property<Guid>("option_contract_id")
                            .HasColumnType("uuid");

                        b1.HasKey("id");

                        b1.HasIndex("option_contract_id");

                        b1.HasIndex("Venue", "VenueSymbol")
                            .IsUnique();

                        b1.ToTable("venue_listings", "instruments");

                        b1.WithOwner()
                            .HasForeignKey("option_contract_id");
                    });

                b.Navigation("VenueListings");
            });
#pragma warning restore 612, 618
    }
}
