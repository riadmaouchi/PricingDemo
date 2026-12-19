using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PricingParameters.Adapters.Persistence.Migrations;

public partial class _20261219085643_ExpiryHolds : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "expiry_holds",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'[]'::jsonb");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "expiry_holds",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters");
    }
}
