import { render } from "@testing-library/react";
import { waterfallThrough } from "../apps/cockpit/src/positions/bookRisk";
import { ExplainedResult } from "../apps/cockpit/src/positions/ExplainedResult";
import { resultParts } from "../apps/cockpit/src/positions/resultSinceReference";

const amounts = {
  delta: 1_250_400,
  gamma: -312_050.25,
  vega: 98_300,
  theta: -45_210.5,
  marks: 0,
  unexplained: -1_204.75,
  trades: 22_480,
  hedges: -1_190_300,
  total: -177_585.5,
};

it.each([757, 400])("shows every part of the result whole in %i px", (width) => {
  render(
    <div style={{ width, padding: 12 }}>
      <ExplainedResult
        steps={waterfallThrough(resultParts, amounts)}
        amounts={amounts}
        since={Date.UTC(2026, 11, 30, 8)}
        onNewReference={() => undefined}
      />
    </div>,
  );

  const parts = [...document.querySelectorAll<HTMLElement>(".desk-explain-part")];
  expect(parts).toHaveLength(9);
  for (const part of parts) {
    for (const shown of part.querySelectorAll<HTMLElement>("dt, dd")) {
      expect(shown.scrollWidth).toBeLessThanOrEqual(shown.clientWidth);
    }
    expect(part.querySelector(".desk-explain-track")?.clientWidth).toBeGreaterThan(40);
  }
});
