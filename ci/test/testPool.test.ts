import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { discoveredTests, inPool, testCountOf } from "../src/testPool.ts";

const settled = () => new Promise<void>((resolve) => setImmediate(resolve));

describe("test pool", () => {
  it("starts the next item as soon as one finishes, never more than its width at once", async () => {
    const releases = new Map<string, () => void>();
    const started: string[] = [];
    const running = inPool(["slow", "quick", "third"], 2, (item) => {
      started.push(item);
      return new Promise<string>((resolve) => releases.set(item, () => resolve(item.toUpperCase())));
    });

    await settled();
    assert.deepEqual(started, ["slow", "quick"]);
    releases.get("quick")!();
    await settled();
    assert.deepEqual(started, ["slow", "quick", "third"]);
    releases.get("third")!();
    releases.get("slow")!();
    assert.deepEqual(await running, ["SLOW", "QUICK", "THIRD"]);
  });

  it("returns nothing for no item and starts each item once when the pool is wider than the list", async () => {
    assert.deepEqual(await inPool([], 4, async (item: number) => item), []);
    const seen: number[] = [];
    assert.deepEqual(await inPool([1, 2], 4, async (item) => (seen.push(item), item * 10)), [10, 20]);
    assert.deepEqual(seen, [1, 2]);
  });

  it("fails when an item fails", async () => {
    await assert.rejects(inPool([1, 2], 2, async (item) => { if (item === 2) throw new Error("scenario failed"); return item; }), /scenario failed/);
  });

  it("reads the tests a listing discovered in one namespace", () => {
    const listing = [
      "Discovered 2 tests in assembly - /workspace/tests/Concurrency.Tests/bin/Release/net11.0/Concurrency.Tests.dll (net11.0|x64)",
      "  Concurrency.Tests.ConcurrencyScenariosTests.Topic_is_provisioned_exactly_once",
      "  Concurrency.Tests.ConcurrencyScenariosTests.Venue_spot_book_never_loses_a_tick",
      "",
      "Discovered 2 tests.",
    ].join("\n");

    assert.deepEqual(discoveredTests(listing, "Concurrency.Tests"), [
      "Concurrency.Tests.ConcurrencyScenariosTests.Topic_is_provisioned_exactly_once",
      "Concurrency.Tests.ConcurrencyScenariosTests.Venue_spot_book_never_loses_a_tick",
    ]);
  });

  it("reads how many tests a run counted, and zero when it printed no summary", () => {
    assert.equal(testCountOf("Test run summary: Passed!\n  total: 1\n  failed: 0\n  succeeded: 1"), 1);
    assert.equal(testCountOf("Test run summary: Zero tests ran\n  total: 0"), 0);
    assert.equal(testCountOf("Résumé de série de tests : Réussite!\n  total : 5"), 5);
    assert.equal(testCountOf("crashed before the summary"), 0);
  });
});
