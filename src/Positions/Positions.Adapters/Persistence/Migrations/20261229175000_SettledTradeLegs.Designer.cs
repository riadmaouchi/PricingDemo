using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using Positions.Adapters.Persistence;

#nullable disable

namespace Positions.Adapters.Persistence.Migrations;

[DbContext(typeof(PositionsDbContext))]
[Migration("20261229175000_SettledTradeLegs")]
partial class _20261229175000_SettledTradeLegs
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("positions")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("Positions.Adapters.Persistence.BookedTradeRecord", b =>
            {
                b.Property<Guid>("TradeId")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("uuid")
                    .HasColumnName("trade_id");

                b.Property<string>("ClientId")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("client_id");

                b.Property<string>("DeskSide")
                    .IsRequired()
                    .HasMaxLength(4)
                    .HasColumnType("character varying(4)")
                    .HasColumnName("desk_side");

                b.Property<DateTimeOffset>("ExecutedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("executed_at");

                b.Property<Guid>("OptionId")
                    .HasColumnType("uuid")
                    .HasColumnName("option_id");

                b.Property<decimal>("Price")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("price");

                b.Property<decimal>("Quantity")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("quantity");

                b.Property<long?>("QuoteVersion")
                    .HasColumnType("bigint")
                    .HasColumnName("quote_version");

                b.Property<Guid?>("RequestId")
                    .HasColumnType("uuid")
                    .HasColumnName("request_id");

                b.HasKey("TradeId");

                b.HasIndex("OptionId");

                b.HasIndex("RequestId");

                b.ToTable("booked_trades", "positions");
            });

        modelBuilder.Entity("Positions.Adapters.Persistence.OptionPositionRecord", b =>
            {
                b.Property<Guid>("OptionId")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("uuid")
                    .HasColumnName("option_id");

                b.Property<decimal>("AverageOpenPrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("average_open_price");

                b.Property<DateOnly>("ExpiryDate")
                    .HasColumnType("date")
                    .HasColumnName("expiry_date");

                b.Property<DateTimeOffset?>("LastTradedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("last_traded_at");

                b.Property<decimal>("NetQuantity")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("net_quantity");

                b.Property<decimal>("RealizedProfitAndLoss")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("realized_profit_and_loss");

                b.Property<string>("Right")
                    .IsRequired()
                    .HasMaxLength(4)
                    .HasColumnType("character varying(4)")
                    .HasColumnName("right");

                b.Property<decimal>("Strike")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("strike");

                b.Property<int>("TradeCount")
                    .HasColumnType("integer")
                    .HasColumnName("trade_count");

                b.Property<string>("UnderlyingSymbol")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.Property<long>("Version")
                    .HasColumnType("bigint")
                    .HasColumnName("version");

                b.HasKey("OptionId");

                b.HasIndex("UnderlyingSymbol");

                b.ToTable("option_positions", "positions");
            });

        modelBuilder.Entity("Positions.Adapters.Persistence.SettledTradeLegRecord", b =>
            {
                b.Property<Guid>("RequestId")
                    .HasColumnType("uuid")
                    .HasColumnName("request_id");

                b.Property<Guid>("OptionId")
                    .HasColumnType("uuid")
                    .HasColumnName("option_id");

                b.Property<decimal>("DeskQuantity")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("desk_quantity");

                b.Property<DateTimeOffset>("SettledAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("settled_at");

                b.HasKey("RequestId", "OptionId");

                b.HasIndex("SettledAt");

                b.ToTable("settled_trade_legs", "positions");
            });
#pragma warning restore 612, 618
    }
}
