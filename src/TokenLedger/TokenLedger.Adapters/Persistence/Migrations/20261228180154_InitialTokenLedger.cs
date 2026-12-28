using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

public partial class _20261228180154_InitialTokenLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "token_ledger");

        migrationBuilder.CreateTable(
            name: "token_accounts",
            schema: "token_ledger",
            columns: table => new
            {
                account_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                balance = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                dollars_awaiting_issuance = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_token_accounts", x => x.account_id);
                table.CheckConstraint("ck_token_accounts_balance", "balance >= 0");
                table.CheckConstraint("ck_token_accounts_dollars_awaiting_issuance", "dollars_awaiting_issuance >= 0");
            });

        migrationBuilder.CreateTable(
            name: "token_movements",
            schema: "token_ledger",
            columns: table => new
            {
                movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                from_account = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                to_account = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                amount = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_token_movements", x => x.movement_id);
                table.CheckConstraint("ck_token_movements_amount", "amount > 0");
            });

        migrationBuilder.CreateTable(
            name: "token_reserve",
            schema: "token_ledger",
            columns: table => new
            {
                reserve_id = table.Column<int>(type: "integer", nullable: false),
                dollars = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                tokens_in_circulation = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_token_reserve", x => x.reserve_id);
                table.CheckConstraint("ck_token_reserve_backed", "tokens_in_circulation <= dollars");
                table.CheckConstraint("ck_token_reserve_only_one", "reserve_id = 1");
            });

        migrationBuilder.CreateIndex(
            name: "IX_token_movements_from_account_sequence",
            schema: "token_ledger",
            table: "token_movements",
            columns: new[] { "from_account", "sequence" });

        migrationBuilder.CreateIndex(
            name: "IX_token_movements_to_account_sequence",
            schema: "token_ledger",
            table: "token_movements",
            columns: new[] { "to_account", "sequence" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "token_accounts",
            schema: "token_ledger");

        migrationBuilder.DropTable(
            name: "token_movements",
            schema: "token_ledger");

        migrationBuilder.DropTable(
            name: "token_reserve",
            schema: "token_ledger");
    }
}
