import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import type { DeskGreeks } from "./positionMarks";
import { WhatIfPanel } from "./WhatIfPanel";
import { scenarioProfitAndLossOf, whatIfScenarioStorageKey } from "./whatIfScenario";

const formatters = formattersFor("fr");
const greeks: DeskGreeks = { delta: -2, gamma: 0.001, vega: -150, theta: 40, positionsOnTheChain: 3 };
const panel = () => screen.getByRole("region", { name: i18next.t("positions.whatIf.title") });
const input = (field: string) => within(panel()).getByLabelText(i18next.t(`positions.whatIf.${field}`));
const partValue = (part: string) => panel().querySelector(`.desk-explain-part--${part} dd`)?.textContent;

describe("what-if panel", () => {
  beforeEach(() => window.localStorage.clear());

  it("starts neutral, says it stays personal and shows the grid", () => {
    render(<WhatIfPanel greeks={greeks} spot={60_000} />);

    expect(within(panel()).getByText(i18next.t("positions.whatIf.personal"))).toHaveClass("panel-hint");
    expect(partValue("total")).toBe(formatters.price.format(0));
    const table = within(panel()).getByRole("table", { name: i18next.t("positions.whatIf.grid") });
    expect(within(table).getAllByRole("row")).toHaveLength(4);
    expect(within(table).getAllByRole("columnheader")).toHaveLength(7);
    expect(within(table).getAllByRole("rowheader")).toHaveLength(3);
  });

  it("moves the position with the scenario typed and keeps it for the next visit", () => {
    const { unmount } = render(<WhatIfPanel greeks={greeks} spot={60_000} />);

    fireEvent.change(input("spotMovePercent"), { target: { value: "5" } });
    fireEvent.change(input("volatilityMovePoints"), { target: { value: "2" } });
    fireEvent.change(input("daysAhead"), { target: { value: "3" } });

    const expected = scenarioProfitAndLossOf(greeks, 60_000, {
      spotMovePercent: 5,
      volatilityMovePoints: 2,
      daysAhead: 3,
    });
    expect(partValue("delta")).toBe(formatters.price.format(expected.delta));
    expect(partValue("gamma")).toBe(formatters.price.format(expected.gamma));
    expect(partValue("vega")).toBe(formatters.price.format(expected.vega));
    expect(partValue("theta")).toBe(formatters.price.format(expected.theta));
    expect(partValue("total")).toBe(formatters.price.format(expected.total));
    expect(JSON.parse(window.localStorage.getItem(whatIfScenarioStorageKey) ?? "null")).toEqual({
      spotMovePercent: 5,
      volatilityMovePoints: 2,
      daysAhead: 3,
    });

    unmount();
    render(<WhatIfPanel greeks={greeks} spot={60_000} />);

    expect(input("daysAhead")).toHaveValue(3);
    expect(partValue("total")).toBe(formatters.price.format(expected.total));
  });

  it("flags a value out of bounds and keeps the last valid scenario", () => {
    render(<WhatIfPanel greeks={greeks} spot={60_000} />);
    fireEvent.change(input("spotMovePercent"), { target: { value: "2" } });

    fireEvent.change(input("spotMovePercent"), { target: { value: "80" } });

    expect(input("spotMovePercent")).toHaveAttribute("aria-invalid", "true");
    expect(within(panel()).getByText(i18next.t("positions.whatIf.outOfBounds"))).toBeInTheDocument();
    expect(partValue("delta")).toBe(formatters.price.format(-2 * 1_200));
    expect(input("volatilityMovePoints")).toHaveAttribute("aria-invalid", "false");

    fireEvent.change(input("spotMovePercent"), { target: { value: "" } });
    expect(input("spotMovePercent")).toHaveAttribute("aria-invalid", "true");
  });

  it("colours losses and gains in the grid and resets to neutral", () => {
    render(<WhatIfPanel greeks={greeks} spot={60_000} />);
    fireEvent.change(input("daysAhead"), { target: { value: "1" } });

    const cells = panel().querySelectorAll("tbody td");
    expect(cells[0]).toHaveClass("desk-what-if-gain");
    expect(cells[18]).toHaveClass("desk-what-if-loss");

    fireEvent.click(within(panel()).getByRole("button", { name: i18next.t("positions.whatIf.reset") }));

    expect(input("daysAhead")).toHaveValue(0);
    expect(partValue("total")).toBe(formatters.price.format(0));
    expect(JSON.parse(window.localStorage.getItem(whatIfScenarioStorageKey) ?? "null")).toEqual({
      spotMovePercent: 0,
      volatilityMovePoints: 0,
      daysAhead: 0,
    });
  });
});
