using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketHistory.Adapters.Persistence.Migrations;

public partial class _20261222182126_InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS timescaledb;");

        migrationBuilder.EnsureSchema(
            name: "market_history");

        migrationBuilder.CreateTable(
            name: "option_quotes",
            schema: "market_history",
            columns: table => new
            {
                venue = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                venue_symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sampled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                strike = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                right = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                bid_price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: true),
                ask_price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: true),
                mark_price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: true),
                mark_implied_volatility = table.Column<double>(type: "double precision", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_option_quotes", x => new { x.venue, x.venue_symbol, x.sampled_at });
            });

        migrationBuilder.CreateTable(
            name: "spot_ticks",
            schema: "market_history",
            columns: table => new
            {
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                venue = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                quoted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_spot_ticks", x => new { x.underlying_symbol, x.venue, x.quoted_at });
            });

        migrationBuilder.CreateIndex(
            name: "IX_option_quotes_underlying_symbol_expiry_date_sampled_at",
            schema: "market_history",
            table: "option_quotes",
            columns: new[] { "underlying_symbol", "expiry_date", "sampled_at" });

        migrationBuilder.Sql("SELECT create_hypertable('market_history.spot_ticks', by_range('quoted_at', INTERVAL '1 day'));");
        migrationBuilder.Sql("SELECT create_hypertable('market_history.option_quotes', by_range('sampled_at', INTERVAL '1 day'));");
        migrationBuilder.Sql("ALTER TABLE market_history.spot_ticks SET (timescaledb.compress, timescaledb.compress_segmentby = 'underlying_symbol, venue', timescaledb.compress_orderby = 'quoted_at');");
        migrationBuilder.Sql("ALTER TABLE market_history.option_quotes SET (timescaledb.compress, timescaledb.compress_segmentby = 'venue, venue_symbol', timescaledb.compress_orderby = 'sampled_at');");
        migrationBuilder.Sql("SELECT add_compression_policy('market_history.spot_ticks', INTERVAL '1 day');");
        migrationBuilder.Sql("SELECT add_compression_policy('market_history.option_quotes', INTERVAL '1 day');");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "option_quotes",
            schema: "market_history");

        migrationBuilder.DropTable(
            name: "spot_ticks",
            schema: "market_history");
    }
}
