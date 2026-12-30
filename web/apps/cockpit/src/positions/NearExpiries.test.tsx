import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { DeskPosition } from "./positionMarks";

const shown = vi.hoisted(() => ({
  boards: {} as Record<string, unknown>,
  positions: {} as { data?: unknown; isError?: boolean; isLoading?: boolean },
}));

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: (selection: { expiryDate: string }) => ({ board: shown.boards[selection.expiryDate] ?? null }),
}));
vi.mock("./useDeskPositions", () => ({
  positionsRefreshInMilliseconds: 3_000,
  useDeskPositions: () => shown.positions,
}));

const { NearExpiries } = await import("./NearExpiries");

const today = "2026-12-04";
const tomorrow = "2026-12-05";

const position = (
  optionId: string,
  strike: number,
  right: "Call" | "Put",
  netQuantity: number,
  expiryDate = today,
): DeskPosition => ({
  optionId,
  underlyingSymbol: "BTC",
  expiryDate,
  strike,
  right,
  netQuantity,
  averageOpenPrice: 1_000,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: null,
});

function boardOf(expiryDate: string) {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      ExpiryDate: expiryDate,
      SpotPrice: 60_000,
      Forward: 60_000,
      Composition: {
        OptionIds: ["call", "put", "far"],
        IsCall: [true, false, true],
        Strikes: [60_600, 59_400, 90_000],
      },
      values: {
        Delta: [0.3, -0.3, 0],
        Gamma: [0.0001, 0.0001, 0],
        Vega: [600, 600, 0],
        Theta: [-3_650, -3_650, 0],
        ModelVolatility: [0.5, 0.5, 0.9],
      },
    }),
  );
  return "board" in application ? application.board : null;
}

const show = () => render(<NearExpiries underlyingSymbol="BTC" />);
const text = (key: string, values = {}) => i18next.t(`positions.nearExpiries.${key}`, values);
const cellsOf = (table: HTMLElement) =>
  within(table)
    .getAllByRole("row")
    .slice(1)
    .map((row) => [...row.children].map((cell) => cell.textContent?.replace(/[\s\u00a0\u202f]/g, " ")));

describe("near expiries of the book", () => {
  beforeEach(() => {
    shown.boards = { [today]: boardOf(today), [tomorrow]: boardOf(tomorrow) };
    shown.positions = { data: [position("call", 60_600, "Call", -10), position("put", 59_400, "Put", -4)] };
  });

  it("counts down to the expiry and tells what to trade before it, wherever the spot finishes", () => {
    show();

    const expiry = screen.getByRole("region", { name: "04 déc. 26" });
    expect(within(expiry).getByRole("heading")).toHaveTextContent("04 déc. 26 22 h 0 min");
    const rows = cellsOf(within(expiry).getByRole("table", { name: text("toHedge", { time: "08:00" }) }));
    expect(rows.map(([, ...trades]) => trades)).toEqual([
      ["Vendre 5,80 BTC", "Acheter 4,00 BTC"],
      ["Vendre 1,80 BTC", "Rien"],
      ["Acheter 8,20 BTC", "Vendre 10,00 BTC"],
    ]);
    expect(rows[1]?.[0]).toBe("ici, 60 000");
  });

  it("lists the strikes the spot may still cross, those within one expected move named at risk", () => {
    shown.positions = {
      data: [
        position("call", 60_600, "Call", -10),
        position("put", 59_400, "Put", -4),
        position("far", 90_000, "Call", 7),
      ],
    };
    show();

    expect(cellsOf(screen.getByRole("table", { name: text("strikes") }))).toEqual([
      ["59 400 à risque", "-1,00 %", "—", "-4", "-4,00"],
      ["60 600 à risque", "+1,00 %", "-10", "—", "-10,00"],
    ]);
  });

  it("says that no held strike is near when they are all far from the spot", () => {
    shown.positions = { data: [position("far", 90_000, "Call", 7)] };
    show();

    expect(screen.getByText(text("noStrike"))).toBeInTheDocument();
  });

  it("shows each near expiry on its own and names what has no value yet", () => {
    shown.positions = {
      data: [
        position("call", 60_600, "Call", 1),
        position("put", 59_400, "Put", 1, tomorrow),
        position("unknown", 61_000, "Call", 1),
      ],
    };
    show();

    expect(screen.getAllByRole("region").map((region) => region.getAttribute("aria-label"))).toEqual([
      "04 déc. 26",
      "05 déc. 26",
    ]);
    expect(screen.getByRole("status")).toHaveTextContent(i18next.t("positions.byStrike.missing", { count: 1 }));
  });

  it("names the next expiry when none is near, and says when nothing is held", () => {
    shown.positions = { data: [position("call", 60_600, "Call", 1, "2027-01-29")] };
    const { unmount } = show();
    expect(screen.getByText(text("none", { days: 2, expiry: "29 janv. 27" }))).toBeInTheDocument();
    unmount();

    shown.positions = { data: [] };
    show();
    expect(screen.getByText(i18next.t("station.noPosition", { underlying: "BTC" }))).toBeInTheDocument();
  });
});
