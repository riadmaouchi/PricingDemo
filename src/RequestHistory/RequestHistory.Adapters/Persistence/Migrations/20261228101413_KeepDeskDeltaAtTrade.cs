using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RequestHistory.Adapters.Persistence.Migrations;

public partial class _20261228101413_KeepDeskDeltaAtTrade : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "desk_dollar_delta_per_package",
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
            name: "desk_dollar_delta_per_package",
            schema: "request_history",
            table: "archived_requests");
    }
}
