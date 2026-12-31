import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { answersOfTheApis, noteOf, scenariosListed, startupWeightsOf } from "../src/measuredFigures.ts";

describe("figures the short checks leave", () => {
  it("counts the end-to-end scenarios and refuses a list it cannot read", () => {
    const figure = scenariosListed("Listing tests:\nTotal: 67 tests in 20 files\n");

    assert.deepEqual(figure, { kind: "scenarios", name: "end-to-end", value: 67 });
    assert.equal(noteOf(figure), "End-to-end scenarios: 67, each with a tag that says when it runs.");
    assert.throws(() => scenariosListed("Error: no config"), /could not be counted/);
  });

  it("gives the requests sent to each API, the refused ones told by the difference", () => {
    const output = [
      "  12 generated, 12 passed",
      "Answers of positions-api against its document",
      "  205 generated, 205 passed",
      "Answers of client-api against its document",
      "  591 generated, 588 passed, 3 failed",
    ].join("\n");
    const figures = answersOfTheApis(output);

    assert.deepEqual(figures, [
      { kind: "api-answers", name: "positions-api", value: 205, outOf: 205 },
      { kind: "api-answers", name: "client-api", value: 588, outOf: 591 },
    ]);
    assert.equal(noteOf(figures[1]), "Schemathesis: client-api, 591 requests, 588 answered as documented.");
  });

  it("weighs each page against its budget and leaves the other lines", () => {
    const figures = startupWeightsOf("index.html startup JavaScript 166.8 KB gzip (budget 167)\nlargest lazy chunk assets/grid.js 252.7 KB (budget 360)\n");

    assert.deepEqual(figures, [{ kind: "startup-kilobytes", name: "index.html", value: 166.8, outOf: 167 }]);
    assert.equal(noteOf(figures[0]), "Page weight: index.html, 166.8 KB at start for a budget of 167.");
  });
});
