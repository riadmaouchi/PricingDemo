using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Positions.Adapters.Persistence.Migrations;

public partial class _20261127132423_InitialPositions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "positions");

        migrationBuilder.CreateTable(
            name: "booked_trades",
            schema: "positions",
            columns: table => new
            {
                trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                option_id = table.Column<Guid>(type: "uuid", nullable: false),
                desk_side = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                executed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_booked_trades", x => x.trade_id);
            });

        migrationBuilder.CreateTable(
            name: "option_positions",
            schema: "positions",
            columns: table => new
            {
                option_id = table.Column<Guid>(type: "uuid", nullable: false),
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                strike = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                right = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                net_quantity = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                average_open_price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                realized_profit_and_loss = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                trade_count = table.Column<int>(type: "integer", nullable: false),
                last_traded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                version = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_option_positions", x => x.option_id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_booked_trades_option_id",
            schema: "positions",
            table: "booked_trades",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "IX_option_positions_underlying_symbol",
            schema: "positions",
            table: "option_positions",
            column: "underlying_symbol");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "booked_trades",
            schema: "positions");

        migrationBuilder.DropTable(
            name: "option_positions",
            schema: "positions");
    }
}
