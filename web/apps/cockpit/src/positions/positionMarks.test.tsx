// @vitest-environment jsdom

import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { DeskPositions } from "./DeskPositions";
import {
  type DeskPosition,
  deskGreeksOf,
  deskPositionsPath,
  groupedByChain,
  isExpiredPosition,
  openPositionsFirst,
  positionMarksOf,
  positionSectionsOf,
  unrealizedProfitAndLossOf,
} from "./positionMarks";

vi.mock("./DeskStressPanel", () => ({ DeskStressPanel: () => null }));
vi.mock("./ValueAtRiskPanel", () => ({ ValueAtRiskPanel: () => null }));

function position(overrides: Partial<DeskPosition> = {}): DeskPosition {
  return {
    optionId: "call-62000",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: 62_000,
    right: "Call",
    netQuantity: -3,
    averageOpenPrice: 3_100,
    realizedProfitAndLoss: 200,
    tradeCount: 4,
    lastTradedAt: "2026-11-27T14:00:00Z",
    ...overrides,
  };
}

function boardWithCallWorth(theoreticalValue: number): TraderBoard {
  const message = traderBoardMessage({
    Sequence: 1,
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    values: {
      TheoreticalValue: [theoreticalValue, 2_000],
      Delta: [0.5, -0.4],
      Gamma: [0.0001, 0.0002],
      Vega: [7_300, 5_000],
      Theta: [-36_500, -18_250],
    },
  });
  message.Composition = { OptionIds: ["call-62000", "put-62000"], IsCall: [true, false], Strikes: [62_000, 62_000] };
  const application = applyTraderBoardMessage(null, message);
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

describe("desk positions", () => {
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("asks the gateway for every position or for one underlying", () => {
    expect(deskPositionsPath()).toBe("/api/positions/");
    expect(deskPositionsPath("ETH")).toBe("/api/positions/?underlyingSymbol=ETH");
  });

  it("marks a position to the theoretical value of the chain on screen", () => {
    const board = boardWithCallWorth(3_000);

    expect(positionMarksOf(board, "call-62000").theoretical).toBe(3_000);
    expect(positionMarksOf(board, "another-option").theoretical).toBeNaN();
    expect(positionMarksOf(null, "call-62000").theoretical).toBeNaN();
    expect(unrealizedProfitAndLossOf(position(), 3_000)).toBe(300);
    expect(unrealizedProfitAndLossOf(position(), Number.NaN)).toBeNaN();
  });

  it("adds up the greeks of the desk positions on the chain on screen, per volatility point and per day", () => {
    const board = boardWithCallWorth(3_000);
    const positions = [
      position({ optionId: "call-62000", netQuantity: -3 }),
      position({ optionId: "put-62000", right: "Put", netQuantity: 2 }),
      position({ optionId: "flat-call", netQuantity: 0 }),
      position({ optionId: "other-chain", netQuantity: 10 }),
    ];

    const greeks = deskGreeksOf(positions, board);

    expect(greeks.positionsOnTheChain).toBe(2);
    expect(greeks.delta).toBeCloseTo(-3 * 0.5 + 2 * -0.4);
    expect(greeks.gamma).toBeCloseTo(-3 * 0.0001 + 2 * 0.0002);
    expect(greeks.vega).toBeCloseTo((-3 * 7_300 + 2 * 5_000) / 100);
    expect(greeks.theta).toBeCloseTo((-3 * -36_500 + 2 * -18_250) / 365);
    expect(deskGreeksOf(positions, null)).toEqual({ delta: 0, gamma: 0, vega: 0, theta: 0, positionsOnTheChain: 0 });
  });

  it("counts a hundred units per index contract in the unrealized result and the greeks", () => {
    const [coin, index] = [position(), position({ underlyingSymbol: "SPX" })];
    const board = boardWithCallWorth(3_000);
    const [ofTheCoin, ofTheIndex] = [deskGreeksOf([coin], board), deskGreeksOf([index], board)];

    expect(unrealizedProfitAndLossOf(index, 3_000)).toBe(30_000);
    for (const greek of ["delta", "gamma", "vega", "theta"] as const) {
      expect(ofTheIndex[greek]).toBeCloseTo(100 * ofTheCoin[greek], 6);
    }
    expect(ofTheIndex.positionsOnTheChain).toBe(1);
  });

  it("tells an expired position from one still trading, the morning of its expiry included", () => {
    const christmas = position({ expiryDate: "2026-12-25" });

    expect(isExpiredPosition(christmas, Date.UTC(2026, 11, 25, 7, 59))).toBe(false);
    expect(isExpiredPosition(christmas, Date.UTC(2026, 11, 25, 8, 0))).toBe(true);
  });

  it("splits positions into open, expired and flat ones, and groups them by chain", () => {
    const now = Date.UTC(2026, 11, 26);
    const expired = position({ optionId: "expired", expiryDate: "2026-12-25" });
    const januaryLow = position({ optionId: "january-low", expiryDate: "2027-01-29", strike: 50_000 });
    const januaryHigh = position({ optionId: "january-high", expiryDate: "2027-01-29", strike: 70_000 });
    const ether = position({ optionId: "ether", underlyingSymbol: "ETH", expiryDate: "2027-01-29", strike: 3_000 });
    const flat = position({ optionId: "flat", netQuantity: 0 });

    const sections = positionSectionsOf([flat, januaryHigh, expired, ether, januaryLow], now);

    expect(
      [sections.open, sections.expired, sections.flat].map((section) => section.map((each) => each.optionId)),
    ).toEqual([["january-low", "january-high", "ether"], ["expired"], ["flat"]]);
    expect(
      groupedByChain(sections.open).map((group) => [group.underlyingSymbol, group.expiryDate, group.positions.length]),
    ).toEqual([
      ["BTC", "2027-01-29", 2],
      ["ETH", "2027-01-29", 1],
    ]);
  });

  it("lists live positions first, then expired ones, then flat ones, by expiry then strike", () => {
    const now = Date.UTC(2026, 11, 26);
    const expired = position({ optionId: "expired", expiryDate: "2026-12-25", strike: 50_000 });
    const january = position({ optionId: "january", expiryDate: "2027-01-29", strike: 55_000 });
    const march = position({ optionId: "march", expiryDate: "2027-03-26", strike: 50_000 });
    const flat = position({ optionId: "flat", expiryDate: "2027-01-29", netQuantity: 0 });

    expect(openPositionsFirst([flat, march, expired, january], now).map((each) => each.optionId)).toEqual([
      "january",
      "march",
      "expired",
      "flat",
    ]);
  });

  it("lists open positions before flat ones, by strike", () => {
    const flat = position({ optionId: "flat", netQuantity: 0, strike: 50_000 });
    const high = position({ optionId: "high", strike: 70_000 });
    const low = position({ optionId: "low", strike: 60_000 });

    expect(openPositionsFirst([flat, high, low], Date.UTC(2026, 10, 28)).map((each) => each.optionId)).toEqual([
      "low",
      "high",
      "flat",
    ]);
  });

  it("shows each position with its unrealized profit and loss against the chain on screen", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(
        async () =>
          new Response(JSON.stringify([position(), position({ optionId: "other", strike: 70_000, netQuantity: 0 })]), {
            status: 200,
          }),
      ),
    );

    render(
      <QueryClientProvider client={new QueryClient()}>
        <DeskPositions board={boardWithCallWorth(3_000)} />
      </QueryClientProvider>,
    );

    const open = await screen.findByRole("row", { name: /BTC 25 déc\. 26 62\s000 C/ });
    expect(
      within(open)
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual([
      expect.stringMatching(/BTC 25 déc\. 26 62\s000 C/),
      "-3",
      expect.stringMatching(/3\s100,00/),
      "—",
      expect.stringMatching(/3\s000,00/),
      "—",
      "300,00",
      "200,00",
      "4",
    ]);
    expect(screen.getByRole("region", { name: "Positions du desk" })).toHaveTextContent(
      /1 ouvertes · 0 échues · 1 soldées · P&L réalisé 400,00/,
    );
    expect(screen.getByRole("row", { name: /^BTC 25 déc\. 26 · 1 position/ })).toHaveTextContent("300,00");
    expect(screen.queryByRole("row", { name: /70\s000 C/ })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Voir 1 position soldée" }));
    expect(screen.getByRole("row", { name: /70\s000 C/ })).toHaveAttribute("data-state", "flat");
    const greeks = screen.getByTestId("desk-greeks");
    expect(greeks).toHaveTextContent("Risque du desk sur cette chaîne · 1 position");
    expect(
      within(greeks)
        .getAllByRole("term")
        .map((term) => term.textContent),
    ).toEqual(["Delta", "Gamma", "Vega $/pt", "Theta $/jour"]);
    expect(
      within(greeks)
        .getAllByRole("definition")
        .map((value) => value.textContent),
    ).toEqual(["-1,5000", "-0,0003", "-219,00", "300,00"]);
  });

  it("says when there is no position yet, and when positions cannot be read", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response("[]", { status: 200 })),
    );
    const { unmount } = render(
      <QueryClientProvider client={new QueryClient()}>
        <DeskPositions board={null} />
      </QueryClientProvider>,
    );
    expect(await screen.findByText(/Aucune position/)).toBeInTheDocument();
    unmount();

    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 503 })),
    );
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <DeskPositions board={null} />
      </QueryClientProvider>,
    );
    expect(await screen.findByRole("alert")).toHaveTextContent("Positions indisponibles pour le moment.");
  });
});
