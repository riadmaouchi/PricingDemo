using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

public partial class _20261228182205_TradeSettlements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "option_holdings",
            schema: "token_ledger",
            columns: table => new
            {
                account_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                option_id = table.Column<Guid>(type: "uuid", nullable: false),
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                strike = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                option_right = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_option_holdings", x => new { x.account_id, x.option_id });
            });

        migrationBuilder.CreateTable(
            name: "trade_settlements",
            schema: "token_ledger",
            columns: table => new
            {
                trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                buyer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                seller = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                option_id = table.Column<Guid>(type: "uuid", nullable: false),
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                strike = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                option_right = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                premium = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                traded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_trade_settlements", x => x.trade_id);
                table.CheckConstraint("ck_trade_settlements_premium", "premium >= 0");
                table.CheckConstraint("ck_trade_settlements_quantity", "quantity > 0");
            });

        migrationBuilder.CreateIndex(
            name: "IX_trade_settlements_buyer_traded_at",
            schema: "token_ledger",
            table: "trade_settlements",
            columns: new[] { "buyer", "traded_at" });

        migrationBuilder.CreateIndex(
            name: "IX_trade_settlements_seller_traded_at",
            schema: "token_ledger",
            table: "trade_settlements",
            columns: new[] { "seller", "traded_at" });

        migrationBuilder.CreateIndex(
            name: "ix_trade_settlements_awaiting",
            schema: "token_ledger",
            table: "trade_settlements",
            column: "traded_at",
            filter: "settled_at IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "option_holdings",
            schema: "token_ledger");

        migrationBuilder.DropTable(
            name: "trade_settlements",
            schema: "token_ledger");
    }
}
