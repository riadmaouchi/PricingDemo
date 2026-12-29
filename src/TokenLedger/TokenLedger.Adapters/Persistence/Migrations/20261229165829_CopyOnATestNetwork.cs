using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

public partial class _20261229165829_CopyOnATestNetwork : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "network",
            schema: "token_ledger",
            table: "token_movements",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "network_transaction",
            schema: "token_ledger",
            table: "token_movements",
            type: "character varying(66)",
            maxLength: 66,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "network",
            schema: "token_ledger",
            table: "token_movements");

        migrationBuilder.DropColumn(
            name: "network_transaction",
            schema: "token_ledger",
            table: "token_movements");
    }
}
