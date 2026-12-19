import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { colourOf, mutationBadge, mutationScoreOf, mutationScoresByContext, mutationTallyOf, rulesBadge } from "../src/projectBadges.ts";

const report = {
  files: {
    "a.cs": { mutants: [{ status: "Killed" }, { status: "Survived" }, { status: "Timeout" }, { status: "CompileError" }] },
    "b.cs": { mutants: [{ status: "NoCoverage" }, { status: "Killed" }, { status: "Ignored" }] },
  },
};

describe("project badges", () => {
  it("counts the mutants a mutation report detected and missed, never those that did not compile or were ignored", () => {
    assert.deepEqual(mutationTallyOf("Gateway.csproj", report), { project: "Gateway.csproj", detected: 3, undetected: 2 });
  });

  it("scores every project together and knows when nothing was tested", () => {
    assert.equal(mutationScoreOf([mutationTallyOf("a", report), { project: "b", detected: 5, undetected: 0 }]), 80);
    assert.equal(mutationScoreOf([]), null);
  });

  it("colours a score by the floors of the project", () => {
    assert.deepEqual([95, 90, 85, 80, 70, 60, 40].map(colourOf), ["brightgreen", "brightgreen", "green", "green", "yellow", "yellow", "orange"]);
  });

  it("writes shields.io endpoint badges", () => {
    assert.deepEqual(rulesBadge(1021, 0), { schemaVersion: 1, label: "rules proved", message: "1,021", color: "brightgreen" });
    assert.deepEqual(rulesBadge(1021, 2), { schemaVersion: 1, label: "rules proved", message: "1,019 / 1,021", color: "red" });
    assert.deepEqual(mutationBadge(81.25), { schemaVersion: 1, label: "mutation score", message: "81.3 %", color: "green" });
  });

  it("scores the mutation of each context from the reports of its projects", () => {
    const tallies = [
      { project: "Pricing.Entities", detected: 90, undetected: 10 },
      { project: "Pricing.UseCases", detected: 30, undetected: 10 },
      { project: "Desk", detected: 0, undetected: 0 },
      { project: "Quoting.Entities", detected: 7, undetected: 1 },
    ];

    assert.deepEqual(mutationScoresByContext(tallies, (project) => project.split(".")[0] ?? project), { Pricing: 85.7, Quoting: 87.5 });
  });
});

