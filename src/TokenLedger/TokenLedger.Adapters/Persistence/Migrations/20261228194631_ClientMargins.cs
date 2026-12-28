using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

public partial class _20261228194631_ClientMargins : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "pledged",
            schema: "token_ledger",
            table: "token_accounts",
            type: "numeric(28,6)",
            precision: 28,
            scale: 6,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.CreateTable(
            name: "margin_calls",
            schema: "token_ledger",
            columns: table => new
            {
                call_id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                account_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                tokens_missing = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                called_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                met_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_margin_calls", x => x.call_id);
                table.CheckConstraint("ck_margin_calls_tokens_missing", "tokens_missing > 0");
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_token_accounts_pledged",
            schema: "token_ledger",
            table: "token_accounts",
            sql: "pledged >= 0");

        migrationBuilder.CreateIndex(
            name: "IX_margin_calls_account_id_called_at",
            schema: "token_ledger",
            table: "margin_calls",
            columns: new[] { "account_id", "called_at" });

        migrationBuilder.CreateIndex(
            name: "ix_margin_calls_open",
            schema: "token_ledger",
            table: "margin_calls",
            column: "account_id",
            unique: true,
            filter: "met_at IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "margin_calls",
            schema: "token_ledger");

        migrationBuilder.DropCheckConstraint(
            name: "ck_token_accounts_pledged",
            schema: "token_ledger",
            table: "token_accounts");

        migrationBuilder.DropColumn(
            name: "pledged",
            schema: "token_ledger",
            table: "token_accounts");
    }
}
