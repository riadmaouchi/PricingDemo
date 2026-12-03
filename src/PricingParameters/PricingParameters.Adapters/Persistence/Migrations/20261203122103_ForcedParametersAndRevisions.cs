using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PricingParameters.Adapters.Persistence.Migrations;

public partial class _20261203122103_ForcedParametersAndRevisions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "changed_by",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters",
            type: "character varying(128)",
            maxLength: 128,
            nullable: false,
            defaultValue: "unattributed");

        migrationBuilder.AddColumn<bool>(
            name: "forces_carry",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "forces_volatility",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "origin",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Trader");

        migrationBuilder.CreateTable(
            name: "underlying_pricing_parameters_revisions",
            schema: "pricing_parameters",
            columns: table => new
            {
                underlying_symbol = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false),
                volatility = table.Column<double>(type: "double precision", nullable: false),
                risk_free_rate = table.Column<double>(type: "double precision", nullable: false),
                dividend_yield = table.Column<double>(type: "double precision", nullable: false),
                forces_volatility = table.Column<bool>(type: "boolean", nullable: false),
                forces_carry = table.Column<bool>(type: "boolean", nullable: false),
                origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                changed_by = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_underlying_pricing_parameters_revisions", x => new { x.underlying_symbol, x.version });
            });

        migrationBuilder.Sql("""
            INSERT INTO pricing_parameters.underlying_pricing_parameters_revisions
                (underlying_symbol, version, volatility, risk_free_rate, dividend_yield, forces_volatility, forces_carry, origin, changed_by, changed_at)
            SELECT underlying_symbol, version, volatility, risk_free_rate, dividend_yield, forces_volatility, forces_carry, origin, changed_by, updated_at
            FROM pricing_parameters.underlying_pricing_parameters
            ON CONFLICT DO NOTHING
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "underlying_pricing_parameters_revisions",
            schema: "pricing_parameters");

        migrationBuilder.DropColumn(
            name: "changed_by",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters");

        migrationBuilder.DropColumn(
            name: "forces_carry",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters");

        migrationBuilder.DropColumn(
            name: "forces_volatility",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters");

        migrationBuilder.DropColumn(
            name: "origin",
            schema: "pricing_parameters",
            table: "underlying_pricing_parameters");
    }
}
