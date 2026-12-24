using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketNews.Adapters.Persistence.Migrations;

public partial class _20261224083536_InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "market_news");

        migrationBuilder.CreateTable(
            name: "economic_events",
            schema: "market_news",
            columns: table => new
            {
                source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                scheduled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_economic_events", x => new { x.source, x.kind, x.scheduled_at });
            });

        migrationBuilder.CreateTable(
            name: "source_readings",
            schema: "market_news",
            columns: table => new
            {
                source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_source_readings", x => x.source);
            });

        migrationBuilder.CreateTable(
            name: "venue_announcements",
            schema: "market_news",
            columns: table => new
            {
                venue = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                source_id = table.Column<string>(type: "text", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                link = table.Column<string>(type: "text", nullable: true),
                published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_venue_announcements", x => new { x.venue, x.source_id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_economic_events_scheduled_at",
            schema: "market_news",
            table: "economic_events",
            column: "scheduled_at");

        migrationBuilder.CreateIndex(
            name: "IX_venue_announcements_published_at",
            schema: "market_news",
            table: "venue_announcements",
            column: "published_at");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "economic_events",
            schema: "market_news");

        migrationBuilder.DropTable(
            name: "source_readings",
            schema: "market_news");

        migrationBuilder.DropTable(
            name: "venue_announcements",
            schema: "market_news");
    }
}
