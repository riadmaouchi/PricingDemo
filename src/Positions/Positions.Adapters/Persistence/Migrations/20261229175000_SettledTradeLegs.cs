using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Positions.Adapters.Persistence.Migrations;

public partial class _20261229175000_SettledTradeLegs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "settled_trade_legs",
            schema: "positions",
            columns: table => new
            {
                request_id = table.Column<Guid>(type: "uuid", nullable: false),
                option_id = table.Column<Guid>(type: "uuid", nullable: false),
                desk_quantity = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_settled_trade_legs", x => new { x.request_id, x.option_id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_settled_trade_legs_settled_at",
            schema: "positions",
            table: "settled_trade_legs",
            column: "settled_at");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "settled_trade_legs",
            schema: "positions");
    }
}
