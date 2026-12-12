using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RequestHistory.Adapters.Persistence.Migrations;

public partial class _20261208201640_InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "request_history");

        migrationBuilder.CreateTable(
            name: "archived_requests",
            schema: "request_history",
            columns: table => new
            {
                request_id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                strategy_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                trade_id = table.Column<Guid>(type: "uuid", nullable: true),
                trade_side = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                trade_price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: true),
                rejection_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                legs = table.Column<string>(type: "jsonb", nullable: false),
                decisions = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_archived_requests", x => x.request_id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_archived_requests_client_id_settled_at",
            schema: "request_history",
            table: "archived_requests",
            columns: new[] { "client_id", "settled_at" });

        migrationBuilder.CreateIndex(
            name: "IX_archived_requests_settled_at",
            schema: "request_history",
            table: "archived_requests",
            column: "settled_at");

        migrationBuilder.CreateIndex(
            name: "IX_archived_requests_underlying_symbol_settled_at",
            schema: "request_history",
            table: "archived_requests",
            columns: new[] { "underlying_symbol", "settled_at" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "archived_requests",
            schema: "request_history");
    }
}
