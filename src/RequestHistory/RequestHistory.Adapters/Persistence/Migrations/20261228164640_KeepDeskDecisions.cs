using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RequestHistory.Adapters.Persistence.Migrations;

public partial class _20261228164640_KeepDeskDecisions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "desk_decisions",
            schema: "request_history",
            columns: table => new
            {
                decision_id = table.Column<Guid>(type: "uuid", nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                decided_by = table.Column<string>(type: "text", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                underlying_symbol = table.Column<string>(type: "text", nullable: true),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                before = table.Column<string>(type: "text", nullable: false),
                after = table.Column<string>(type: "text", nullable: false),
                reason = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_desk_decisions", x => x.decision_id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_desk_decisions_decided_at",
            schema: "request_history",
            table: "desk_decisions",
            column: "decided_at");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "desk_decisions",
            schema: "request_history");
    }
}
