using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RequestHistory.Adapters.Persistence.Migrations;

public partial class _20261230124606_KeepLastShownPrices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "last_ask",
            schema: "request_history",
            table: "archived_requests",
            type: "numeric(28,10)",
            precision: 28,
            scale: 10,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "last_bid",
            schema: "request_history",
            table: "archived_requests",
            type: "numeric(28,10)",
            precision: 28,
            scale: 10,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "last_ask",
            schema: "request_history",
            table: "archived_requests");

        migrationBuilder.DropColumn(
            name: "last_bid",
            schema: "request_history",
            table: "archived_requests");
    }
}
