import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { daysLeftOf, PositionCard } from "./PositionCard";
import type { MarkedLine } from "./portfolioMarks";

const now = Date.parse("2026-12-20T09:00:00Z");

function line(overrides: Partial<MarkedLine> = {}): MarkedLine {
  return {
    optionId: "c-60",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: 60_000,
    right: "Call",
    netContracts: -2,
    isExpired: false,
    mark: 1_000,
    markSource: "theoretical",
    value: -2_000,
    delta: -1.1,
    gamma: null,
    thetaPerDay: null,
    spot: 60_000,
    vegaPerVolatilityPoint: null,
    ...overrides,
  };
}

function card(position: MarkedLine, actions: { onClose?: () => void; onRoll?: () => void } = {}) {
  render(
    <ul>
      <PositionCard line={position} now={now} onClose={actions.onClose} onRoll={actions.onRoll} />
    </ul>,
  );
  return screen.getByRole("listitem");
}

describe("position card of a client", () => {
  it("counts the days left to 08:00 UTC of the expiry, none once it passed", () => {
    expect(daysLeftOf("BTC", "2026-12-25", now)).toBe(5);
    expect(daysLeftOf("BTC", "2026-12-20", now)).toBeNull();
  });

  it("names the option, tells the days left and shows a short position with its mark, value and delta", () => {
    const shown = card(line());

    expect(shown.querySelector(".position-card-state")?.textContent).toBe(
      formattersFor("fr").relativeTime.format(5, "day"),
    );
    expect(shown).toHaveTextContent("−2");
    expect(shown).toHaveTextContent(i18next.t("client.portfolio.theoretical"));
    expect(shown.querySelector("svg.position-card-payoff")).toHaveAttribute("aria-hidden", "true");
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("says an expired position is expired and offers the actions it is given", () => {
    const onClose = vi.fn();
    const onRoll = vi.fn();
    const shown = card(line({ isExpired: true, mark: null }), { onClose, onRoll });

    expect(shown).toHaveClass("position-card--expired");
    expect(shown).toHaveTextContent(i18next.t("trades.portfolio.expired"));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.portfolio.close") }));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.portfolio.roll") }));
    expect(onClose).toHaveBeenCalledOnce();
    expect(onRoll).toHaveBeenCalledOnce();
  });
});
