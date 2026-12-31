import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { newMigrationsBetween } from "../src/newMigrations.ts";

const positions = "src/Positions/Positions.Adapters";
const inPositions = (migration: string) => `${positions}/Persistence/Migrations/${migration}.cs`;
const released = [inPositions("20261217183344_BookedTradeOrigin"), inPositions("20261127132423_InitialPositions"), inPositions("PositionsDbContextModelSnapshot")];

describe("new migrations", () => {
  it("start after the latest one of the base branch, whatever the order of the files", () => {
    assert.deepEqual(newMigrationsBetween(released, [...released, inPositions("20261229175000_SettledTradeLegs")]), [{ adapters: positions, after: "20261217183344_BookedTradeOrigin" }]);
  });

  it("are none when only a designer file, the snapshot or something else changed", () => {
    assert.deepEqual(newMigrationsBetween(released, [...released, inPositions("20261217183344_BookedTradeOrigin.Designer"), "src/Positions/Positions.Api/Program.cs"]), []);
  });

  it("leave out a database that no release holds yet, since nobody reads it", () => {
    assert.deepEqual(newMigrationsBetween([], released), []);
  });
});
