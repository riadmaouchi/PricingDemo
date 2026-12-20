import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { explorationStrategyOf, iterationsOfAChange } from "../src/concurrencyExploration.ts";

describe("concurrency exploration", () => {
  it("explores a change at random and a deeper run with the probabilistic strategy", () => {
    assert.equal(explorationStrategyOf(iterationsOfAChange), "random");
    assert.equal(explorationStrategyOf(100), "random");
    assert.equal(explorationStrategyOf(3_000), "probabilistic");
  });
});
