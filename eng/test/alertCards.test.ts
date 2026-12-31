import assert from "node:assert/strict";
import { globSync, readFileSync } from "node:fs";
import { describe, it } from "node:test";

const chart = "deploy/helm/pricing-platform";
const rules = globSync([`${chart}/files/alerts/*.yaml`, `${chart}/templates/*.yaml`]).map((file) => readFileSync(file, "utf8")).join("\n");
const alerts = rules
  .split(/^\s*- alert: /m)
  .slice(1)
  .map((rule) => ({ alert: /^\w+/.exec(rule)?.[0], severity: /\bseverity: (\w+)/.exec(rule)?.[1] }));
const cards = readFileSync("docs/alerts.md", "utf8").split(/^### /m).slice(1);
const cardOf = (alert: string | undefined) => cards.find((card) => card.startsWith(`${alert}\n`));

describe("cards of the alerts", () => {
  it("exist for every alert, and for nothing else", () => {
    assert.ok(alerts.length > 20);
    assert.deepEqual(cards.map((card) => card.split("\n")[0]).sort(), [...new Set(alerts.map(({ alert }) => alert))].sort());
  });

  for (const { alert, severity } of alerts) {
    it(`say what ${alert} (${severity}) means, what to look at and what to do`, () => {
      const card = cardOf(alert) ?? assert.fail(`no card for ${alert} in docs/alerts.md`);

      assert.match(card, new RegExp(`^- \\*\\*Means\\*\\* \\(${severity}\\): .+`, "m"));
      assert.match(card, /^- \*\*Look at\*\*: .+/m);
      assert.match(card, /^- \*\*Do\*\*: .+/m);
    });
  }
});
