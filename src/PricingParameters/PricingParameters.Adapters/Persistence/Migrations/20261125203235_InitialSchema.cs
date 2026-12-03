using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PricingParameters.Adapters.Persistence.Migrations;

public partial class _20261125203235_InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "pricing_parameters");

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            schema: "pricing_parameters",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                topic_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                guarantee = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                message_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                payload = table.Column<byte[]>(type: "bytea", nullable: false),
                headers = table.Column<string>(type: "jsonb", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                dispatched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_outbox_messages", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "underlying_pricing_parameters",
            schema: "pricing_parameters",
            columns: table => new
            {
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                volatility = table.Column<double>(type: "double precision", nullable: false),
                risk_free_rate = table.Column<double>(type: "double precision", nullable: false),
                dividend_yield = table.Column<double>(type: "double precision", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_underlying_pricing_parameters", x => x.underlying_symbol);
            });

        migrationBuilder.CreateIndex(
            name: "IX_outbox_messages_occurred_at",
            schema: "pricing_parameters",
            table: "outbox_messages",
            column: "occurred_at",
            filter: "dispatched_at IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "outbox_messages",
            schema: "pricing_parameters");

        migrationBuilder.DropTable(
            name: "underlying_pricing_parameters",
            schema: "pricing_parameters");
    }
}
