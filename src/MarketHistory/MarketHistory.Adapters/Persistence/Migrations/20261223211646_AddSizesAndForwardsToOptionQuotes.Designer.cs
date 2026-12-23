using System;
using MarketHistory.Adapters.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MarketHistory.Adapters.Persistence.Migrations;

[DbContext(typeof(MarketHistoryDbContext))]
[Migration("20261223211646_AddSizesAndForwardsToOptionQuotes")]
partial class _20261223211646_AddSizesAndForwardsToOptionQuotes
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("market_history")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("MarketHistory.Adapters.Persistence.OptionQuoteRecord", b =>
            {
                b.Property<string>("Venue")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("venue");

                b.Property<string>("VenueSymbol")
                    .HasMaxLength(64)
                    .HasColumnType("character varying(64)")
                    .HasColumnName("venue_symbol");

                b.Property<DateTimeOffset>("SampledAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("sampled_at");

                b.Property<decimal?>("AskAmount")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("ask_amount");

                b.Property<decimal?>("AskPrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("ask_price");

                b.Property<decimal?>("BidAmount")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("bid_amount");

                b.Property<decimal?>("BidPrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("bid_price");

                b.Property<DateOnly>("ExpiryDate")
                    .HasColumnType("date")
                    .HasColumnName("expiry_date");

                b.Property<decimal?>("ForwardIndexPrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("forward_index_price");

                b.Property<decimal?>("ForwardPrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("forward_price");

                b.Property<bool?>("IsForwardFuturesPrice")
                    .HasColumnType("boolean")
                    .HasColumnName("is_forward_futures_price");

                b.Property<double?>("MarkImpliedVolatility")
                    .HasColumnType("double precision")
                    .HasColumnName("mark_implied_volatility");

                b.Property<decimal?>("MarkPrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("mark_price");

                b.Property<string>("Right")
                    .IsRequired()
                    .HasMaxLength(4)
                    .HasColumnType("character varying(4)")
                    .HasColumnName("right");

                b.Property<decimal>("Strike")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("strike");

                b.Property<string>("UnderlyingSymbol")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.HasKey("Venue", "VenueSymbol", "SampledAt");

                b.HasIndex("UnderlyingSymbol", "ExpiryDate", "SampledAt");

                b.ToTable("option_quotes", "market_history");
            });

        modelBuilder.Entity("MarketHistory.Adapters.Persistence.SpotTickRecord", b =>
            {
                b.Property<string>("UnderlyingSymbol")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.Property<string>("Venue")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("venue");

                b.Property<DateTimeOffset>("QuotedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("quoted_at");

                b.Property<decimal>("Price")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("price");

                b.HasKey("UnderlyingSymbol", "Venue", "QuotedAt");

                b.ToTable("spot_ticks", "market_history");
            });

        modelBuilder.Entity("MarketHistory.Adapters.Persistence.TradedSecondRecord", b =>
            {
                b.Property<string>("UnderlyingSymbol")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.Property<string>("Venue")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("venue");

                b.Property<DateTimeOffset>("StartsAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("starts_at");

                b.Property<decimal>("High")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("high");

                b.Property<decimal>("Low")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("low");

                b.Property<int>("TradeCount")
                    .HasColumnType("integer")
                    .HasColumnName("trade_count");

                b.Property<decimal>("Volume")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("volume");

                b.Property<decimal>("VolumeWeightedPrice")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("volume_weighted_price");

                b.HasKey("UnderlyingSymbol", "Venue", "StartsAt");

                b.ToTable("traded_seconds", "market_history");
            });
#pragma warning restore 612, 618
    }
}
