using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

public partial class _20261228184609_ExpiryResults : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "delivery_prices",
            schema: "token_ledger",
            columns: table => new
            {
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                price = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_delivery_prices", x => new { x.underlying_symbol, x.expiry_date });
                table.CheckConstraint("ck_delivery_prices_price", "price > 0");
            });

        migrationBuilder.CreateIndex(
            name: "ix_option_holdings_open",
            schema: "token_ledger",
            table: "option_holdings",
            column: "expiry_date",
            filter: "quantity <> 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "delivery_prices",
            schema: "token_ledger");

        migrationBuilder.DropIndex(
            name: "ix_option_holdings_open",
            schema: "token_ledger",
            table: "option_holdings");
    }
}
