using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RequestHistory.Adapters.Persistence.Migrations;

public partial class _20261220101711_KeepMarkOuts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "mark_outs",
            schema: "request_history",
            table: "archived_requests",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'[]'::jsonb");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "mark_outs",
            schema: "request_history",
            table: "archived_requests");
    }
}
