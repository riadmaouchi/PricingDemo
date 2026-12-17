using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Positions.Adapters.Persistence.Migrations;

public partial class _20261217183344_BookedTradeOrigin : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "client_id",
            schema: "positions",
            table: "booked_trades",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "quote_version",
            schema: "positions",
            table: "booked_trades",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "request_id",
            schema: "positions",
            table: "booked_trades",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_booked_trades_request_id",
            schema: "positions",
            table: "booked_trades",
            column: "request_id");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_booked_trades_request_id",
            schema: "positions",
            table: "booked_trades");

        migrationBuilder.DropColumn(
            name: "client_id",
            schema: "positions",
            table: "booked_trades");

        migrationBuilder.DropColumn(
            name: "quote_version",
            schema: "positions",
            table: "booked_trades");

        migrationBuilder.DropColumn(
            name: "request_id",
            schema: "positions",
            table: "booked_trades");
    }
}
