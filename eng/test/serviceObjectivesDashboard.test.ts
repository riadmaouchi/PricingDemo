import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";

const files = "deploy/helm/pricing-platform/files";
const rules = readFileSync(`${files}/alerts/service-objectives.yaml`, "utf8");
const dashboard = JSON.parse(readFileSync(`${files}/dashboards/service-objectives.json`, "utf8")) as { panels: { title: string; targets: { expr: string }[] }[] };
const recorded = new Set([...rules.matchAll(/- record: (\S+)/g)].map(([, measure]) => measure));

describe("dashboard of the service objectives", () => {
  for (const { title, targets } of dashboard.panels) {
    it(`reads only what the rules write: ${title}`, () => {
      const read = targets.flatMap(({ expr }) => expr.match(/\bslo:[\w:]+/g) ?? []);

      assert.deepEqual(read.filter((measure) => !recorded.has(measure)), []);
      assert.ok(read.length > 0 || targets.every(({ expr }) => expr.includes("ALERTS{")));
    });
  }

  it("shows every alert of the objectives", () => {
    const alerts = [...rules.matchAll(/- alert: (\S+)/g)].map(([, alert]) => alert);

    assert.ok(alerts.length > 0);
    assert.deepEqual(alerts.filter((alert) => !/^.+ErrorBudgetBurning$/.test(alert ?? "")), []);
  });
});
