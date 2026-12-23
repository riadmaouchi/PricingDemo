using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketHistory.Adapters.Persistence.Migrations;

public partial class _20261223211646_AddSizesAndForwardsToOptionQuotes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "ask_amount",
            schema: "market_history",
            table: "option_quotes",
            type: "numeric(28,10)",
            precision: 28,
            scale: 10,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "bid_amount",
            schema: "market_history",
            table: "option_quotes",
            type: "numeric(28,10)",
            precision: 28,
            scale: 10,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "forward_index_price",
            schema: "market_history",
            table: "option_quotes",
            type: "numeric(28,10)",
            precision: 28,
            scale: 10,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "forward_price",
            schema: "market_history",
            table: "option_quotes",
            type: "numeric(28,10)",
            precision: 28,
            scale: 10,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_forward_futures_price",
            schema: "market_history",
            table: "option_quotes",
            type: "boolean",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ask_amount",
            schema: "market_history",
            table: "option_quotes");

        migrationBuilder.DropColumn(
            name: "bid_amount",
            schema: "market_history",
            table: "option_quotes");

        migrationBuilder.DropColumn(
            name: "forward_index_price",
            schema: "market_history",
            table: "option_quotes");

        migrationBuilder.DropColumn(
            name: "forward_price",
            schema: "market_history",
            table: "option_quotes");

        migrationBuilder.DropColumn(
            name: "is_forward_futures_price",
            schema: "market_history",
            table: "option_quotes");
    }
}
