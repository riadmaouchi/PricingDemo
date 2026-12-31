import assert from "node:assert/strict";
import { existsSync, globSync, readFileSync } from "node:fs";
import { basename } from "node:path";
import { describe, it } from "node:test";

interface Panel {
  title: string;
  type: string;
  targets: { expr: string }[];
  fieldConfig: { defaults: { thresholds?: unknown; color?: unknown } };
  options?: { legend?: { displayMode?: string; placement?: string } };
}

const chart = "deploy/helm/pricing-platform";
const dashboards = globSync(`${chart}/files/dashboards/*.json`).map((file) => ({
  name: basename(file, ".json"),
  panels: (JSON.parse(readFileSync(file, "utf8")) as { panels: Panel[] }).panels,
}));
const guide = readFileSync("docs/dashboards.md", "utf8").split(/^## /m);
const alertRules = globSync([`${chart}/files/alerts/*.yaml`, `${chart}/templates/observability.yaml`]).map((file) => readFileSync(file, "utf8"));
const quantilesOutsideLatencies = (text: string) => (text.match(/histogram_quantile\(.*/g) ?? []).filter((quantile) => !/_seconds_bucket\b/.test(quantile));

describe("dashboards", () => {
  for (const { name, panels } of dashboards) {
    it(`are explained with a picture: ${name}`, () => {
      const picture = `images/dashboards/${name}.png`;
      const section = guide.find((candidate) => candidate.includes(`(${picture})`)) ?? assert.fail(`no picture of ${name} in docs/dashboards.md`);

      assert.ok(existsSync(`docs/${picture}`));
      assert.deepEqual(panels.map(({ title }) => title).filter((title) => !section.includes(`**${title}**`)), []);
    });

    it(`name every curve and judge no figure by the default thresholds of Grafana: ${name}`, () => {
      const cutLegends = panels.filter(({ options }) => options?.legend?.displayMode === "table" && options.legend.placement !== "right");
      const unjudged = panels.filter(({ type, fieldConfig }) => ["stat", "bargauge"].includes(type) && !fieldConfig.defaults.thresholds && !fieldConfig.defaults.color);

      assert.deepEqual([...cutLegends, ...unjudged].map(({ title }) => title), []);
    });
  }

  it("and alerts read quantiles of latencies only, the one kind of measure with buckets of its own", () => {
    const expressions = dashboards.flatMap(({ panels }) => panels.flatMap(({ targets }) => targets.map(({ expr }) => expr)));

    assert.ok(expressions.some((expression) => expression.includes("histogram_quantile(")));
    assert.deepEqual([...expressions, ...alertRules].flatMap(quantilesOutsideLatencies), []);
  });
});
