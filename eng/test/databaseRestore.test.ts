import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { clusterOf, contentOf, contentQueryOf, databaseOfCluster, isArchived, ownerOf, readerOf, type RestoredDatabase, restoreProblemsOf, restoreReport, sameContent, tablesQueryOf } from "../databaseRestore.ts";

const chains = { table: "instruments.option_chains", rows: 12, digest: "42" };
const migrations = { table: 'instruments."__EFMigrationsHistory"', rows: 9, digest: "7" };
const identical: RestoredDatabase = { name: "instruments", source: [chains, migrations], restored: [migrations, chains] };

describe("restore of the databases from their backups", () => {
  it("names the cluster, the schema and the tables of a database", () => {
    assert.equal(clusterOf("market-history"), "pricing-platform-market-history-db");
    assert.equal(databaseOfCluster("pricing-platform-market-history-db"), "market-history");
    assert.match(tablesQueryOf("market-history"), /schemaname = 'market_history'/);
    assert.deepEqual([ownerOf("market-history"), readerOf("market-history")], ["market_history", "market_history_runtime"]);
  });

  it("reads the accounts of Keycloak where Keycloak keeps them", () => {
    assert.match(tablesQueryOf("keycloak"), /schemaname = 'public'/);
    assert.equal(readerOf("keycloak"), "keycloak");
  });

  it("reads every table in one answer", () => {
    assert.equal(contentQueryOf(["a.b", "a.c"]).split(" union all ").length, 2);
    assert.deepEqual(contentOf('instruments.option_chains|12|42\ninstruments."__EFMigrationsHistory"|9|7\n'), identical.source);
    assert.throws(() => contentOf("SET"), /unreadable table content: SET/);
  });

  it("accepts a restored database that holds the same rows", () => {
    assert.deepEqual(restoreProblemsOf(identical), []);
    assert.match(restoreReport([identical], 61.4), /in 61 s[\s\S]*\| instruments \| 2 \| 12 \| identical \|/);
  });

  it("names what a restore lost, changed or added", () => {
    const trades = { table: "instruments.trades", rows: 1, digest: "1" };

    assert.deepEqual(restoreProblemsOf({ ...identical, restored: [migrations] }), ["instruments: instruments.option_chains is missing once restored"]);
    assert.deepEqual(restoreProblemsOf({ ...identical, restored: [migrations, { ...chains, rows: 11 }] }), ["instruments: instruments.option_chains holds 11 rows once restored instead of 12"]);
    assert.deepEqual(restoreProblemsOf({ ...identical, restored: [migrations, { ...chains, digest: "43" }] }), ["instruments: instruments.option_chains holds other values once restored"]);
    assert.deepEqual(restoreProblemsOf({ ...identical, restored: [migrations, chains, trades] }), ["instruments: instruments.trades appeared with the restore"]);
    assert.match(restoreReport([{ ...identical, restored: [] }], 1), /\| different \|/);
  });

  it("proves nothing on an empty database", () => {
    const empty = { ...chains, rows: 0, digest: "0" };

    assert.deepEqual(restoreProblemsOf({ name: "positions", source: [], restored: [] }), ["positions holds no table, nothing was proven"]);
    assert.deepEqual(restoreProblemsOf({ name: "instruments", source: [migrations, empty], restored: [migrations, empty] }), ["instruments was empty before its restore, nothing was proven"]);
    assert.deepEqual(restoreProblemsOf({ name: "positions", source: [migrations, empty], restored: [migrations, empty] }), []);
  });

  it("knows when the last write is archived and when a database is quiet", () => {
    assert.ok(isArchived("000000010000000000000005", "000000010000000000000005"));
    assert.ok(!isArchived("000000010000000000000004", "000000010000000000000005"));
    assert.ok(!isArchived("", "000000010000000000000005"));
    assert.ok(sameContent([chains], [{ ...chains }]) && !sameContent([chains], [{ ...chains, digest: "43" }]));
  });
});
