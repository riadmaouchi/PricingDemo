import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { DeskPosition } from "./positionMarks";
import { resultReferenceKeyOf } from "./resultSinceReference";

const shown = vi.hoisted(() => ({
  boardListeners: new Set<() => void>(),
  boards: {} as Record<string, unknown>,
  positions: {} as { data?: unknown; isError?: boolean; isLoading?: boolean },
}));

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", async () => {
  const { useSyncExternalStore } = await import("react");
  return {
    useOptionChainStream: (selection: { expiryDate: string }) => ({
      board: useSyncExternalStore(
        (listener) => {
          shown.boardListeners.add(listener);
          return () => shown.boardListeners.delete(listener);
        },
        () => shown.boards[selection.expiryDate] ?? null,
      ),
    }),
  };
});
vi.mock("./useDeskPositions", () => ({
  positionsRefreshInMilliseconds: 3_000,
  useDeskPositions: () => shown.positions,
}));

const { BookResult } = await import("./BookResult");

const expiryDate = "2027-01-29";
const held: DeskPosition = {
  optionId: "call",
  underlyingSymbol: "BTC",
  expiryDate,
  strike: 60_000,
  right: "Call",
  netQuantity: 2,
  averageOpenPrice: 900,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: null,
};

function boardAt(deskFair: number, spot: number) {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      ExpiryDate: expiryDate,
      SpotPrice: spot,
      Composition: { OptionIds: ["call"], IsCall: [true], Strikes: [60_000] },
      values: {
        TheoreticalValue: [deskFair],
        DeskFairValue: [deskFair],
        Delta: [0.5],
        Gamma: [0],
        Vega: [5_000],
        Theta: [0],
        ModelVolatility: [0.5],
      },
    }),
  );
  return "board" in application ? application.board : null;
}

function streamBoard(board: unknown) {
  act(() => {
    shown.boards = { [expiryDate]: board };
    for (const listener of shown.boardListeners) {
      listener();
    }
  });
}

function show(describeHedgeResult: () => Promise<unknown>) {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const { unmount } = render(
    <QueryClientProvider client={queries}>
      <QuoteRequestClientContext.Provider value={{ describeHedgeResult } as unknown as QuoteRequestClient}>
        <BookResult underlyingSymbol="BTC" />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return { unmount, refreshHedges: () => act(() => queries.refetchQueries()) };
}

const hedges = (Result: string | null) => async () => ({
  Result,
  UnderlyingsNotMeasured: [],
  Underlyings: [{ UnderlyingSymbol: "BTC", Result }],
});
const text = (key: string, values = {}) => i18next.t(`positions.explain.${key}`, values);
const amountOf = (part: string) => document.querySelector(`.desk-explain-part--${part} dd`)?.textContent;
const explained = () => screen.findByRole("region", { name: text("title") });

describe("result of the moment", () => {
  beforeEach(() => {
    window.localStorage.clear();
    shown.boards = { [expiryDate]: boardAt(1_000, 60_000) };
    shown.positions = { data: [held, { ...held, optionId: "ether", underlyingSymbol: "ETH" }] };
  });

  it("starts from zero, then explains the move of the market and of the hedges", async () => {
    let result = "-40";
    const view = show(() => hedges(result)());
    await explained();
    expect(amountOf("total")).toBe("0,00");

    streamBoard(boardAt(1_060, 60_100));
    result = "-90";
    await view.refreshHedges();

    await waitFor(() => expect(amountOf("hedges")).toBe("-50,00"));
    expect([amountOf("delta"), amountOf("unexplained"), amountOf("trades"), amountOf("total")]).toEqual([
      "100,00",
      "20,00",
      "0,00",
      "70,00",
    ]);
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("keeps its reference when the view is opened again, until the trader takes a new one", async () => {
    const first = show(hedges("0"));
    await explained();
    first.unmount();
    shown.boards = { [expiryDate]: boardAt(1_060, 60_100) };

    show(hedges("0"));
    await explained();
    expect(amountOf("total")).toBe("120,00");

    fireEvent.click(screen.getByRole("button", { name: text("newReference") }));
    expect(amountOf("total")).toBe("0,00");
    expect(window.localStorage.getItem(resultReferenceKeyOf("BTC"))).toContain("60100");
  });

  it("says the hedges are left out when their result is not known", async () => {
    show(() => Promise.reject(new Error("engine restarting")));

    await explained();
    expect(screen.getByRole("status")).toHaveTextContent(text("withoutHedges"));
  });

  it("counts the options it cannot price", async () => {
    shown.boards = { [expiryDate]: boardAt(Number.NaN, 60_000) };
    show(hedges("0"));
    await explained();
    expect(screen.getByRole("status")).toHaveTextContent(text("notMeasured", { count: 1 }));
  });

  it("waits for every chain of the book before it takes a reference", async () => {
    shown.boards = {};
    show(hedges("0"));
    expect(screen.getByText(i18next.t("positions.ladder.waiting"))).toBeInTheDocument();
    expect(window.localStorage.length).toBe(0);

    streamBoard(boardAt(1_000, 60_000));
    await explained();
    expect(amountOf("total")).toBe("0,00");
  });

  it("works without the storage of the browser", async () => {
    const refused = vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("storage refused");
    });
    const full = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("storage full");
    });
    show(hedges("0"));
    await explained();
    expect(amountOf("total")).toBe("0,00");
    refused.mockRestore();
    full.mockRestore();
  });

  it("says when the positions load or cannot be read", () => {
    shown.positions = { isLoading: true };
    const loading = show(hedges("0"));
    expect(screen.getByLabelText(i18next.t("positions.loading"))).toBeInTheDocument();
    loading.unmount();

    shown.positions = { isError: true };
    show(hedges("0"));
    expect(screen.getByText(i18next.t("positions.unavailable"))).toBeInTheDocument();
  });
});
