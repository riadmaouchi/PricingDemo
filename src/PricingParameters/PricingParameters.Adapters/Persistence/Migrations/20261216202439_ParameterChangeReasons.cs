using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PricingParameters.Adapters.Persistence.Migrations;

public partial class _20261216202439_ParameterChangeReasons : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "reason",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters_revisions",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "reason",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters_revisions");
    }
}
