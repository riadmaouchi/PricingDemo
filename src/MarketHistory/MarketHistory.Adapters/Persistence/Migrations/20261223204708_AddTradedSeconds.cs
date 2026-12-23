using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketHistory.Adapters.Persistence.Migrations;

public partial class _20261223204708_AddTradedSeconds : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "traded_seconds",
            schema: "market_history",
            columns: table => new
            {
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                venue = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                volume = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                low = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                high = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                volume_weighted_price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                trade_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_traded_seconds", x => new { x.underlying_symbol, x.venue, x.starts_at });
            });

        migrationBuilder.Sql("SELECT create_hypertable('market_history.traded_seconds', by_range('starts_at', INTERVAL '1 day'));");
        migrationBuilder.Sql("ALTER TABLE market_history.traded_seconds SET (timescaledb.compress, timescaledb.compress_segmentby = 'underlying_symbol, venue', timescaledb.compress_orderby = 'starts_at');");
        migrationBuilder.Sql("SELECT add_compression_policy('market_history.traded_seconds', INTERVAL '1 day');");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "traded_seconds",
            schema: "market_history");
    }
}
