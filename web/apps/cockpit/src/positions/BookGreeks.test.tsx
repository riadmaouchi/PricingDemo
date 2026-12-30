import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { fireEvent, render, screen, within } from "@testing-library/react";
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

const { BookGreeks, deltaLimitOf } = await import("./BookGreeks");

const position = (optionId: string, strike: number, netQuantity: number, expiryDate = "2027-01-29"): DeskPosition => ({
  optionId,
  underlyingSymbol: "BTC",
  expiryDate,
  strike,
  right: "Call",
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
      Composition: { OptionIds: ["sold", "bought"], IsCall: [true, true], Strikes: [60_000, 70_000] },
      values: {
        Delta: [0.5, 0.2],
        Gamma: [0.0001, 0.00005],
        Vega: [6_000, 3_000],
        Theta: [-3_650, -3_650],
        ModelVolatility: [0.5, 0.5],
      },
    }),
  );
  return "board" in application ? application.board : null;
}

const show = (deltaLimit: number | null = 5_000_000) =>
  render(<BookGreeks underlyingSymbol="BTC" deltaLimit={deltaLimit} />);
const text = (key: string, values = {}) => i18next.t(`positions.byStrike.${key}`, values);
const mapOf = (greek: string) => screen.getByRole("table", { name: text(greek) });

describe("greeks of the book by strike and expiry", () => {
  beforeEach(() => {
    shown.boards = { "2027-01-29": boardOf("2027-01-29") };
    shown.positions = { data: [position("sold", 60_000, -10), position("bought", 70_000, 4)] };
  });

  it("starts on the gamma, with the contracts held in each cell and the strike of the spot marked", () => {
    show();

    const row = within(mapOf("gamma")).getByRole("row", { name: /^60\s000/ });
    expect(row).toHaveAttribute("data-nearest-the-spot", "true");
    const [cell] = within(row).getAllByRole("cell");
    expect(cell).toHaveTextContent("-10 C -0,60");
    expect(cell).toHaveAttribute("data-sign", "negative");
    expect(cell?.style.getPropertyValue("--greek-tint")).toBe("40%");
    expect(within(mapOf("gamma")).getByRole("row", { name: /^70\s000/ })).not.toHaveAttribute("data-nearest-the-spot");
  });

  it("says where the gamma is dangerous and what it costs of the delta limit", () => {
    show(100_000);

    const danger = screen.getByRole("region", { name: text("danger.title") });
    const note = within(danger).getByRole("note");
    expect(note.textContent).toMatch(/29 janv\. 27/);
    expect(note.textContent).toMatch(/de la limite de delta/);
    expect(within(danger).getAllByRole("listitem")).toHaveLength(9);
  });

  it("says the book is safe when it only holds bought options, and nothing of a limit it does not know", () => {
    shown.positions = { data: [position("bought", 70_000, 4)] };
    show(null);

    expect(screen.getByRole("note")).toHaveTextContent(text("danger.none"));
  });

  it("shows another greek with its main sources", () => {
    show();
    fireEvent.click(screen.getByRole("radio", { name: text("vega") }));

    expect(within(mapOf("vega")).getAllByRole("row").at(-1)).toHaveTextContent("-480");
    const sources = screen.getByRole("region", { name: text("sources.vega") });
    expect(within(sources).getAllByRole("listitem")[0]).toHaveTextContent(
      /^83\s% : 29 janv\. 27, strike 60\s000 \(-600\)$/,
    );
    expect(screen.queryByRole("region", { name: text("danger.title") })).toBeNull();
  });

  it("names the options it cannot value yet, and waits while it has none", () => {
    shown.positions = { data: [position("sold", 60_000, -1), position("later", 60_000, 1, "2027-03-26")] };
    const { unmount } = show();
    expect(screen.getByRole("status")).toHaveTextContent(text("missing", { count: 1 }));
    unmount();

    shown.boards = {};
    show();
    expect(screen.getByText(i18next.t("positions.ladder.waiting"))).toBeInTheDocument();
  });

  it("says when the desk holds nothing, when positions load and when they cannot be read", () => {
    shown.positions = { data: [] };
    const empty = show();
    expect(screen.getByText(i18next.t("station.noPosition", { underlying: "BTC" }))).toBeInTheDocument();
    empty.unmount();

    shown.positions = { isLoading: true };
    const loading = show();
    expect(screen.getByLabelText(i18next.t("positions.loading"))).toBeInTheDocument();
    loading.unmount();

    shown.positions = { isError: true };
    show();
    expect(screen.getByText(i18next.t("positions.unavailable"))).toBeInTheDocument();
  });

  it("reads the delta limit the desk has now", () => {
    expect(deltaLimitOf({ MaximumNetDollarDeltaPerUnderlying: "5000000" } as DeskQuotingMessage)).toBe(5_000_000);
    expect(deltaLimitOf(null)).toBeNull();
  });
});
