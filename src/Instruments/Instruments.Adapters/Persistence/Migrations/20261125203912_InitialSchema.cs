using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Instruments.Adapters.Persistence.Migrations;

public partial class _20261125203912_InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "instruments");

        migrationBuilder.CreateTable(
            name: "option_contracts",
            schema: "instruments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                option_right = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                strike = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                listed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_option_contracts", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            schema: "instruments",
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
            name: "venue_listings",
            schema: "instruments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                venue = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                venue_symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                premium_currency = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                contract_multiplier = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                minimum_quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                tick_sizes = table.Column<string>(type: "jsonb", nullable: false),
                delisted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                option_contract_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_venue_listings", x => x.id);
                table.ForeignKey(
                    name: "FK_venue_listings_option_contracts_option_contract_id",
                    column: x => x.option_contract_id,
                    principalSchema: "instruments",
                    principalTable: "option_contracts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_option_contracts_symbol",
            schema: "instruments",
            table: "option_contracts",
            column: "symbol",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_option_contracts_underlying_symbol_expiry_date_strike",
            schema: "instruments",
            table: "option_contracts",
            columns: new[] { "underlying_symbol", "expiry_date", "strike" });

        migrationBuilder.CreateIndex(
            name: "IX_outbox_messages_occurred_at",
            schema: "instruments",
            table: "outbox_messages",
            column: "occurred_at",
            filter: "dispatched_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_venue_listings_option_contract_id",
            schema: "instruments",
            table: "venue_listings",
            column: "option_contract_id");

        migrationBuilder.CreateIndex(
            name: "IX_venue_listings_venue_venue_symbol",
            schema: "instruments",
            table: "venue_listings",
            columns: new[] { "venue", "venue_symbol" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "outbox_messages",
            schema: "instruments");

        migrationBuilder.DropTable(
            name: "venue_listings",
            schema: "instruments");

        migrationBuilder.DropTable(
            name: "option_contracts",
            schema: "instruments");
    }
}
