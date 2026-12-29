using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

public partial class _20261228200741_TwoPeopleAndFreezes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "approved_by",
            schema: "token_ledger",
            table: "token_movements",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "freeze_reason",
            schema: "token_ledger",
            table: "token_accounts",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "frozen_at",
            schema: "token_ledger",
            table: "token_accounts",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "frozen_by",
            schema: "token_ledger",
            table: "token_accounts",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "frozen_by_subject",
            schema: "token_ledger",
            table: "token_accounts",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "issuance_requests",
            schema: "token_ledger",
            columns: table => new
            {
                movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                account_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                amount = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                requested_by_subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_issuance_requests", x => x.movement_id);
                table.CheckConstraint("ck_issuance_requests_amount", "amount > 0");
            });

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            schema: "token_ledger",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                topic_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                guarantee = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                message_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                payload = table.Column<byte[]>(type: "bytea", nullable: false),
                headers = table.Column<string>(type: "jsonb", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                dispatched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failed_attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_outbox_messages", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_outbox_messages_occurred_at",
            schema: "token_ledger",
            table: "outbox_messages",
            column: "occurred_at",
            filter: "dispatched_at IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "issuance_requests",
            schema: "token_ledger");

        migrationBuilder.DropTable(
            name: "outbox_messages",
            schema: "token_ledger");

        migrationBuilder.DropColumn(
            name: "approved_by",
            schema: "token_ledger",
            table: "token_movements");

        migrationBuilder.DropColumn(
            name: "freeze_reason",
            schema: "token_ledger",
            table: "token_accounts");

        migrationBuilder.DropColumn(
            name: "frozen_at",
            schema: "token_ledger",
            table: "token_accounts");

        migrationBuilder.DropColumn(
            name: "frozen_by",
            schema: "token_ledger",
            table: "token_accounts");

        migrationBuilder.DropColumn(
            name: "frozen_by_subject",
            schema: "token_ledger",
            table: "token_accounts");
    }
}
