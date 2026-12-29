using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

public partial class _20261229175349_WaitingMovementsByNetwork : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_token_movements_by_network",
            schema: "token_ledger",
            table: "token_movements",
            columns: new[] { "network", "sequence" },
            filter: "kind <> 'Deposit'");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_token_movements_by_network",
            schema: "token_ledger",
            table: "token_movements");
    }
}
