using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using RequestHistory.Adapters.Persistence;

#nullable disable

namespace RequestHistory.Adapters.Persistence.Migrations;

[DbContext(typeof(RequestHistoryDbContext))]
[Migration("20261230124606_KeepLastShownPrices")]
partial class _20261230124606_KeepLastShownPrices
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("request_history")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("RequestHistory.Adapters.Persistence.ArchivedRequestRecord", b =>
            {
                b.Property<Guid>("RequestId")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("uuid")
                    .HasColumnName("request_id");

                b.Property<string>("ClientId")
                    .IsRequired()
                    .HasMaxLength(256)
                    .HasColumnType("character varying(256)")
                    .HasColumnName("client_id");

                b.Property<string>("Decisions")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("decisions");

                b.Property<decimal?>("DeskDollarDeltaPerPackage")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("desk_dollar_delta_per_package");

                b.Property<decimal?>("LastAsk")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("last_ask");

                b.Property<decimal?>("LastBid")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("last_bid");

                b.Property<string>("Legs")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("legs");

                b.Property<string>("MarkOuts")
                    .IsRequired()
                    .ValueGeneratedOnAdd()
                    .HasColumnType("jsonb")
                    .HasColumnName("mark_outs")
                    .HasDefaultValueSql("'[]'::jsonb");

                b.Property<string>("Outcome")
                    .IsRequired()
                    .HasMaxLength(16)
                    .HasColumnType("character varying(16)")
                    .HasColumnName("outcome");

                b.Property<decimal>("Quantity")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("quantity");

                b.Property<string>("RejectionReason")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("rejection_reason");

                b.Property<DateTimeOffset>("RequestedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("requested_at");

                b.Property<decimal?>("ScreenMidAtTrade")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("screen_mid_at_trade");

                b.Property<DateTimeOffset>("SettledAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("settled_at");

                b.Property<string>("StrategyName")
                    .IsRequired()
                    .HasMaxLength(64)
                    .HasColumnType("character varying(64)")
                    .HasColumnName("strategy_name");

                b.Property<Guid?>("TradeId")
                    .HasColumnType("uuid")
                    .HasColumnName("trade_id");

                b.Property<decimal?>("TradePrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("trade_price");

                b.Property<string>("TradeSide")
                    .HasMaxLength(4)
                    .HasColumnType("character varying(4)")
                    .HasColumnName("trade_side");

                b.Property<string>("UnderlyingSymbol")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.HasKey("RequestId");

                b.HasIndex("SettledAt");

                b.HasIndex("ClientId", "SettledAt");

                b.HasIndex("UnderlyingSymbol", "SettledAt");

                b.ToTable("archived_requests", "request_history");
            });

        modelBuilder.Entity("RequestHistory.Adapters.Persistence.DeskDecisionRecord", b =>
            {
                b.Property<Guid>("DecisionId")
                    .HasColumnType("uuid")
                    .HasColumnName("decision_id");

                b.Property<string>("After")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("after");

                b.Property<string>("Before")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("before");

                b.Property<DateTimeOffset>("DecidedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("decided_at");

                b.Property<string>("DecidedBy")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("decided_by");

                b.Property<DateOnly?>("ExpiryDate")
                    .HasColumnType("date")
                    .HasColumnName("expiry_date");

                b.Property<string>("Kind")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("kind");

                b.Property<string>("Reason")
                    .HasColumnType("text")
                    .HasColumnName("reason");

                b.Property<string>("UnderlyingSymbol")
                    .HasColumnType("text")
                    .HasColumnName("underlying_symbol");

                b.HasKey("DecisionId");

                b.HasIndex("DecidedAt");

                b.ToTable("desk_decisions", "request_history");
            });
#pragma warning restore 612, 618
    }
}
