using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Instruments.Adapters.Persistence.Migrations;

public partial class _20261228114338_PostponedOutboxMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "failed_attempts",
            schema: "instruments",
            table: "outbox_messages",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "next_attempt_at",
            schema: "instruments",
            table: "outbox_messages",
            type: "timestamp with time zone",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "failed_attempts",
            schema: "instruments",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "next_attempt_at",
            schema: "instruments",
            table: "outbox_messages");
    }
}
