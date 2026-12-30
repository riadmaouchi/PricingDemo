import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { mostSavedShocks, savedShocksKey } from "./namedShocks";
import type { DeskGreeks } from "./positionMarks";
import { WhatIfPanel } from "./WhatIfPanel";

const formatters = formattersFor("fr");
const longDelta: DeskGreeks = { delta: 2, gamma: 0, vega: 0, theta: 0, positionsOnTheChain: 1 };
const shocks = () => screen.getByRole("region", { name: i18next.t("positions.shocks.title") });
const line = (name: string) => within(shocks()).getByRole("button", { name: new RegExp(`^${name}`) });
const usual = (name: string) => line(i18next.t(`positions.shocks.usual.${name}`));
const typed = (field: string) => screen.getByLabelText(i18next.t(`positions.whatIf.${field}`));
const nameField = () => within(shocks()).getByRole("textbox", { name: i18next.t("positions.shocks.name") });
const saveButton = () => within(shocks()).getByRole("button", { name: i18next.t("positions.shocks.save") });
const show = (greeks = longDelta) => render(<WhatIfPanel greeks={greeks} spot={60_000} />);

describe("shocks beside the what-if", () => {
  beforeEach(() => window.localStorage.clear());

  it("tells what each shock would cost, marks the worst and applies the one chosen", () => {
    show();

    expect(usual("crash").querySelector(".named-shock-loss")?.textContent).toBe(formatters.price.format(-24_000));
    expect(usual("rally").querySelector(".named-shock-gain")?.textContent).toBe(formatters.price.format(12_000));
    expect(within(shocks()).getAllByText(i18next.t("positions.shocks.worst"))).toHaveLength(1);
    expect(within(usual("crash")).getByText(i18next.t("positions.shocks.worst"))).toBeInTheDocument();

    fireEvent.click(usual("crash"));
    expect(typed("spotMovePercent")).toHaveValue(-20);
    expect(typed("volatilityMovePoints")).toHaveValue(20);
  });

  it("proposes the hedge that improves the worst case, and says when there is none", () => {
    const { rerender } = show();
    const proposal = (key: "sellHedge" | "buyHedge", worst: number) =>
      i18next.t(`positions.shocks.${key}`, {
        units: formatters.amount.format(2),
        worst: formatters.price.format(worst),
        hedged: formatters.price.format(0),
      });
    expect(shocks().querySelector(".named-shocks-hedge")?.textContent).toBe(proposal("sellHedge", -24_000));

    rerender(<WhatIfPanel greeks={{ ...longDelta, delta: -2 }} spot={60_000} />);
    expect(shocks().querySelector(".named-shocks-hedge")?.textContent).toBe(proposal("buyHedge", -12_000));

    rerender(<WhatIfPanel greeks={{ ...longDelta, delta: 0 }} spot={60_000} />);
    expect(within(shocks()).getByText(i18next.t("positions.shocks.noHedge"))).toBeInTheDocument();
    expect(within(shocks()).queryByText(i18next.t("positions.shocks.worst"))).toBeNull();
  });

  it("saves the scenario typed under a name, keeps it for the next visit and forgets it", () => {
    const { unmount } = show();
    expect(saveButton()).toBeDisabled();
    fireEvent.change(typed("spotMovePercent"), { target: { value: "-30" } });
    fireEvent.change(typed("daysAhead"), { target: { value: "2" } });
    fireEvent.change(nameField(), { target: { value: "Election" } });
    fireEvent.click(saveButton());

    expect(nameField()).toHaveValue("");
    expect(within(line("Election")).getByText(i18next.t("positions.shocks.worst"))).toBeInTheDocument();
    expect(line("Election")).toHaveTextContent(new RegExp(i18next.t("positions.shocks.days", { count: 2 })));

    unmount();
    show();
    expect(line("Election")).toBeInTheDocument();
    fireEvent.click(
      within(shocks()).getByRole("button", { name: i18next.t("positions.shocks.forget", { name: "Election" }) }),
    );
    expect(within(shocks()).queryByText("Election")).toBeNull();
    expect(window.localStorage.getItem(savedShocksKey)).toBe("[]");
  });

  it("says when no more shock can be saved, and still lets one be replaced", () => {
    const full = Array.from({ length: mostSavedShocks }, (_, index) => ({
      name: `Choc ${index}`,
      scenario: { spotMovePercent: index, volatilityMovePoints: 0, daysAhead: 0 },
    }));
    window.localStorage.setItem(savedShocksKey, JSON.stringify(full));
    show();

    fireEvent.change(nameField(), { target: { value: "Encore un" } });
    expect(saveButton()).toBeDisabled();
    expect(
      within(shocks()).getByText(i18next.t("positions.shocks.full", { count: mostSavedShocks })),
    ).toBeInTheDocument();
    fireEvent.change(nameField(), { target: { value: "Choc 1" } });
    expect(saveButton()).toBeEnabled();
  });

  it("works without the storage of the browser", () => {
    const refused = () => {
      throw new Error("storage refused");
    };
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(refused);
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(refused);
    show();
    fireEvent.change(nameField(), { target: { value: "Election" } });
    fireEvent.click(saveButton());

    expect(line("Election")).toBeInTheDocument();
    vi.restoreAllMocks();
  });
});
