using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PricingParameters.Adapters.Persistence.Migrations;

public partial class _20261228114339_PostponedOutboxMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "failed_attempts",
            schema: "pricing_parameters",
            table: "outbox_messages",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "next_attempt_at",
            schema: "pricing_parameters",
            table: "outbox_messages",
            type: "timestamp with time zone",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "failed_attempts",
            schema: "pricing_parameters",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "next_attempt_at",
            schema: "pricing_parameters",
            table: "outbox_messages");
    }
}
