import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { after, describe, it } from "node:test";
import {
  contractingMigrationsBetween,
  contractingOperationsOf,
  contractingVerdict,
  mappedTablesOf,
  stillMappedBy,
} from "../src/contractingMigrations.ts";

const snapshot = `
modelBuilder
    .HasDefaultSchema("positions")
    .HasAnnotation("ProductVersion", "11.0.1");

modelBuilder.Entity("Positions.Adapters.Persistence.BookedTradeRecord", b =>
    {
        b.Property<Guid>("TradeId")
            .HasColumnName("trade_id");

        b.Property<string>("ClientId")
            .HasColumnName("client_id");

        b.ToTable("booked_trades", "positions");
    });

modelBuilder.Entity("Positions.Adapters.Persistence.OutboxRecord", b =>
    {
        b.Property<long>("Id")
            .HasColumnName("id");

        b.ToTable("outbox");
    });
`;

const migration = (up: string, down = "") => `
public partial class Change : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
${up}
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
${down}
    }
}
`;

const dropClientId = `        migrationBuilder.DropColumn(
            name: "client_id",
            schema: "positions",
            table: "booked_trades");`;

describe("contracting migrations", () => {
  const root = mkdtempSync(join(tmpdir(), "contracting-"));
  after(() => rmSync(root, { recursive: true, force: true }));

  const write = (path: string, content: string) => {
    mkdirSync(dirname(path), { recursive: true });
    writeFileSync(path, content);
  };

  it("reads only what the migration does on the way up", () => {
    const operations = contractingOperationsOf(
      "20261219_Drop",
      migration(
        `${dropClientId}
        migrationBuilder.RenameTable(
            name: "outbox",
            schema: "positions",
            newName: "outbox_messages");`,
        `        migrationBuilder.DropTable(
            name: "booked_trades",
            schema: "positions");`,
      ),
    );

    assert.deepEqual(operations, [
      { migration: "20261219_Drop", kind: "DropColumn", schema: "positions", table: "booked_trades", column: "client_id" },
      { migration: "20261219_Drop", kind: "RenameTable", schema: "positions", table: "outbox", column: null },
    ]);
  });

  it("knows the columns each table of the snapshot maps, under the default schema when none is named", () => {
    const mapped = mappedTablesOf(snapshot);

    assert.deepEqual([...(mapped.get("positions.booked_trades") ?? [])], ["trade_id", "client_id"]);
    assert.deepEqual([...(mapped.get("positions.outbox") ?? [])], ["id"]);
  });

  it("refuses only what the base branch still maps", () => {
    const mapped = mappedTablesOf(snapshot);
    const operation = { migration: "m", kind: "DropColumn" as const, schema: "positions", table: "booked_trades", column: "client_id" };

    assert.equal(stillMappedBy(operation, mapped, ["positions"]), true);
    assert.equal(stillMappedBy({ ...operation, column: "legacy_note" }, mapped, ["positions"]), false);
    assert.equal(stillMappedBy({ ...operation, kind: "DropTable", table: "outbox", column: null, schema: null }, mapped, ["positions"]), true);
    assert.equal(stillMappedBy({ ...operation, kind: "DropTable", table: "archive", column: null }, mapped, ["positions"]), false);
  });

  it("fails a new migration dropping a mapped column, and ignores the migrations already on the base branch", () => {
    const directory = "src/Positions/Positions.Adapters/Persistence/Migrations";
    const baseline = join(root, "baseline");
    const current = join(root, "current");
    write(join(baseline, directory, "PositionsDbContextModelSnapshot.cs"), snapshot);
    write(join(baseline, directory, "20261101_Old.cs"), migration(dropClientId));
    write(join(current, directory, "20261101_Old.cs"), migration(dropClientId));
    write(join(current, directory, "20261219_DropClient.cs"), migration(dropClientId));
    write(join(current, directory, "20261219_DropClient.Designer.cs"), migration(dropClientId));

    const verdict = contractingMigrationsBetween(baseline, current);

    assert.equal(verdict.passed, false);
    assert.match(verdict.report, /20261219_DropClient: DropColumn of column booked_trades\.client_id/);
    assert.doesNotMatch(verdict.report, /20261101_Old/);
  });

  it("passes a migration that drops what the base branch already stopped mapping", () => {
    const directory = "src/Positions/Positions.Adapters/Persistence/Migrations";
    const baseline = join(root, "baseline-unmapped");
    const current = join(root, "current-unmapped");
    write(join(baseline, directory, "PositionsDbContextModelSnapshot.cs"), snapshot.replace('.HasColumnName("client_id")', ""));
    write(join(current, directory, "20261219_DropClient.cs"), migration(dropClientId));

    const verdict = contractingMigrationsBetween(baseline, current);

    assert.deepEqual(verdict, contractingVerdict([], 1));
    assert.match(verdict.report, /1 new migration/);
  });
});
