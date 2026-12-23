import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it, vi } from "vitest";
import type { DeskPosition } from "./positionMarks";

const streamed = vi.hoisted(() => ({ boards: {} as Record<string, unknown>, followed: [] as string[] }));

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: (selection: { expiryDate: string }) => {
    streamed.followed.push(selection.expiryDate);
    return { board: streamed.boards[selection.expiryDate] ?? null };
  },
}));

const { BookRiskLadder } = await import("./BookRiskLadder");

const now = Date.UTC(2026, 11, 20, 10);

function boardOf(expiryDate: string, delta: number): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      UnderlyingSymbol: "BTC",
      ExpiryDate: expiryDate,
      SpotPrice: 50_000,
      Composition: { OptionIds: [`c-${expiryDate}`], IsCall: [true], Strikes: [50_000] },
      values: { Delta: [delta], Gamma: [0], Vega: [0], Theta: [0] },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

const position = (expiryDate: string, netQuantity: number, underlyingSymbol = "BTC"): DeskPosition => ({
  optionId: `c-${expiryDate}`,
  underlyingSymbol,
  expiryDate,
  strike: 50_000,
  right: "Call",
  netQuantity,
  averageOpenPrice: 1_000,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: "2026-12-19T10:00:00Z",
});

describe("BookRiskLadder", () => {
  it("follows every open chain of the underlying and ladders their profit and loss by spot move, with the book total", () => {
    streamed.boards = { "2026-12-25": boardOf("2026-12-25", 0.5), "2027-03-26": boardOf("2027-03-26", 0.25) };
    streamed.followed = [];

    render(
      <BookRiskLadder
        underlyingSymbol="BTC"
        now={now}
        positions={[
          position("2026-12-25", 2),
          position("2027-03-26", -4),
          position("2026-12-18", 5),
          position("2027-06-25", 0),
          position("2026-12-25", 9, "ETH"),
        ]}
      />,
    );

    expect(new Set(streamed.followed)).toEqual(new Set(["2026-12-25", "2027-03-26"]));
    const ladder = screen.getByRole("region", { name: i18next.t("positions.ladder.title", { underlying: "BTC" }) });
    const upTen = within(ladder)
      .getAllByRole("row")
      .find((row) => row.getAttribute("data-spot-move") === "10") as HTMLElement;
    const cells = within(upTen)
      .getAllByRole("cell")
      .map((cell) => cell.textContent?.replace(/\s/g, " "));
    const formatters = formattersFor("fr");
    const shown = (value: number) => formatters.amount.format(value).replace(/\s/g, " ");
    expect(cells).toEqual([shown(5_000), shown(-5_000), shown(0)]);
    expect(within(ladder).getAllByRole("columnheader")).toHaveLength(4);
  });

  it("ladders the book under the volatility shock the trader picks", () => {
    streamed.boards = { "2026-12-25": boardOf("2026-12-25", 0.5) };
    render(<BookRiskLadder underlyingSymbol="BTC" now={now} positions={[position("2026-12-25", 2)]} />);
    const shock = screen.getByRole("group", { name: i18next.t("positions.ladder.volatilityMove") });

    fireEvent.click(
      within(shock).getByRole("button", { name: i18next.t("positions.ladder.volatilityPoints", { points: "+5" }) }),
    );

    expect(
      within(shock).getByRole("button", { name: i18next.t("positions.ladder.volatilityPoints", { points: "+5" }) }),
    ).toHaveAttribute("aria-pressed", "true");
  });

  it("waits for the chains before showing a ladder", () => {
    streamed.boards = {};

    render(<BookRiskLadder underlyingSymbol="BTC" now={now} positions={[position("2026-12-25", 2)]} />);

    expect(screen.getByText(i18next.t("positions.ladder.waiting"))).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
  });
});
