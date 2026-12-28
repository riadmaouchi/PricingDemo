using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using PricingParameters.Adapters.Persistence;

#nullable disable

namespace PricingParameters.Adapters.Persistence.Migrations;

[DbContext(typeof(PricingParametersDbContext))]
[Migration("20261228114339_PostponedOutboxMessages")]
partial class _20261228114339_PostponedOutboxMessages
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("pricing_parameters")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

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

                b.ToTable("outbox_messages", "pricing_parameters");
            });

        modelBuilder.Entity("PricingParameters.Entities.PricingParametersRevision", b =>
            {
                b.Property<string>("UnderlyingSymbol")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.Property<long>("Version")
                    .HasColumnType("bigint")
                    .HasColumnName("version");

                b.Property<DateTimeOffset>("ChangedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("changed_at");

                b.Property<string>("ChangedBy")
                    .IsRequired()
                    .HasMaxLength(128)
                    .HasColumnType("character varying(128)")
                    .HasColumnName("changed_by");

                b.Property<double>("DividendYield")
                    .HasColumnType("double precision")
                    .HasColumnName("dividend_yield");

                b.Property<bool>("ForcesCarry")
                    .HasColumnType("boolean")
                    .HasColumnName("forces_carry");

                b.Property<bool>("ForcesVolatility")
                    .HasColumnType("boolean")
                    .HasColumnName("forces_volatility");

                b.Property<string>("Origin")
                    .IsRequired()
                    .HasMaxLength(16)
                    .HasColumnType("character varying(16)")
                    .HasColumnName("origin");

                b.Property<string>("Reason")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("reason");

                b.Property<double>("RiskFreeRate")
                    .HasColumnType("double precision")
                    .HasColumnName("risk_free_rate");

                b.Property<double>("Volatility")
                    .HasColumnType("double precision")
                    .HasColumnName("volatility");

                b.HasKey("UnderlyingSymbol", "Version");

                b.ToTable("underlying_pricing_parameters_revisions", "pricing_parameters");
            });

        modelBuilder.Entity("PricingParameters.Entities.UnderlyingPricingParameters", b =>
            {
                b.Property<string>("UnderlyingSymbol")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.Property<string>("ChangedBy")
                    .IsRequired()
                    .ValueGeneratedOnAdd()
                    .HasMaxLength(128)
                    .HasColumnType("character varying(128)")
                    .HasDefaultValue("unattributed")
                    .HasColumnName("changed_by");

                b.Property<double>("DividendYield")
                    .HasColumnType("double precision")
                    .HasColumnName("dividend_yield");

                b.Property<string>("ExpiryHolds")
                    .IsRequired()
                    .ValueGeneratedOnAdd()
                    .HasColumnType("jsonb")
                    .HasColumnName("expiry_holds")
                    .HasDefaultValueSql("'[]'::jsonb");

                b.Property<bool>("ForcesCarry")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("boolean")
                    .HasDefaultValue(false)
                    .HasColumnName("forces_carry");

                b.Property<bool>("ForcesVolatility")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("boolean")
                    .HasDefaultValue(false)
                    .HasColumnName("forces_volatility");

                b.Property<string>("Origin")
                    .IsRequired()
                    .ValueGeneratedOnAdd()
                    .HasMaxLength(16)
                    .HasColumnType("character varying(16)")
                    .HasDefaultValue("Trader")
                    .HasColumnName("origin");

                b.Property<double>("RiskFreeRate")
                    .HasColumnType("double precision")
                    .HasColumnName("risk_free_rate");

                b.Property<DateTimeOffset>("UpdatedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("updated_at");

                b.Property<long>("Version")
                    .IsConcurrencyToken()
                    .HasColumnType("bigint")
                    .HasColumnName("version");

                b.Property<double>("Volatility")
                    .HasColumnType("double precision")
                    .HasColumnName("volatility");

                b.HasKey("UnderlyingSymbol");

                b.ToTable("underlying_pricing_parameters", "pricing_parameters");
            });
#pragma warning restore 612, 618
    }
}
