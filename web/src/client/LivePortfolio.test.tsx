import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it, vi } from "vitest";
import { applyTraderBoardMessage, type TraderBoard } from "../chains/traderBoard";
import { traderBoardMessage } from "../chains/traderBoardMessages.testkit";
import { formattersFor } from "../i18n/deskLanguage";
import type { Portfolio } from "./portfolio";

const streamed = vi.hoisted(() => ({ board: null as unknown, selections: new Set<unknown>() }));

vi.mock("../chains/useOptionChainStream", () => ({
  useOptionChainStream: (selection: unknown) => {
    streamed.selections.add(selection);
    return { board: streamed.board };
  },
}));

const { LivePortfolio } = await import("./LivePortfolio");

function boardOf(): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      Composition: { OptionIds: ["c-50"], IsCall: [true], Strikes: [50_000] },
      values: { BidPrice: [1_000], AskPrice: [1_100], Delta: [0.5], Vega: [40] },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

const portfolio: Portfolio = {
  lines: [
    {
      optionId: "c-50",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 50_000,
      right: "Call",
      netContracts: 2,
      isExpired: false,
    },
  ],
  netPremiumPaid: 1_900,
  trades: 1,
};

const formatters = formattersFor("fr");
const shown = (text: string) => text.replace(/\s/g, " ");

describe("live portfolio of a client", () => {
  it("shows the market value, the profit against the premium paid, delta and vega, and the mark of each position", async () => {
    streamed.board = boardOf();

    render(<LivePortfolio portfolio={portfolio} />);

    const figures = screen.getByText(i18next.t("client.portfolio.value"));
    await waitFor(() => expect(figures.nextElementSibling).toHaveTextContent(shown(formatters.price.format(2_100))));
    const profit = screen.getByText(i18next.t("client.portfolio.profitAndLoss")).nextElementSibling;
    expect(profit).toHaveTextContent(shown(`+${formatters.price.format(200)}`));
    expect(profit).toHaveClass("portfolio-figure--positive");
    const row = within(screen.getByRole("table")).getAllByRole("row")[1] as HTMLElement;
    expect(row).toHaveTextContent(shown(formatters.price.format(1_050)));
    expect(row).toHaveTextContent(shown(formatters.greek.format(1)));
  });

  it("tells the client what its portfolio would make or lose for a spot and volatility move it types", async () => {
    streamed.board = boardOf();
    render(<LivePortfolio portfolio={portfolio} />);
    const whatIf = screen.getByRole("region", { name: i18next.t("client.portfolio.whatIf.title") });
    const spot = within(whatIf).getByLabelText(i18next.t("client.portfolio.whatIf.spotMovePercent"));
    const volatility = within(whatIf).getByLabelText(i18next.t("client.portfolio.whatIf.volatilityMovePoints"));

    fireEvent.change(spot, { target: { value: "10" } });
    fireEvent.change(volatility, { target: { value: "2" } });

    const expected = 2 * 0.5 * 6_000 + 2 * 0.4 * 2;
    await waitFor(() =>
      expect(within(whatIf).getByRole("status")).toHaveTextContent(
        shown(i18next.t("client.portfolio.whatIf.outcome", { amount: `+${formatters.price.format(expected)}` })),
      ),
    );

    fireEvent.change(spot, { target: { value: "80" } });
    expect(within(whatIf).getByRole("status")).toHaveTextContent(i18next.t("client.portfolio.whatIf.outOfBounds"));
    expect(spot).toHaveAttribute("aria-invalid", "true");
  });

  it("says a position waits for its market until its chain arrives", () => {
    streamed.board = null;

    render(<LivePortfolio portfolio={portfolio} />);

    expect(screen.getByText(i18next.t("client.portfolio.waiting"))).toBeInTheDocument();
    expect(screen.getByText(i18next.t("client.portfolio.value")).nextElementSibling).toHaveTextContent("—");
  });

  it("follows each chain with one selection however often the portfolio is rendered again", async () => {
    streamed.board = boardOf();
    streamed.selections.clear();

    const { rerender } = render(<LivePortfolio portfolio={portfolio} />);
    rerender(<LivePortfolio portfolio={{ ...portfolio, lines: portfolio.lines.map((line) => ({ ...line })) }} />);

    await waitFor(() =>
      expect(screen.getByText(i18next.t("client.portfolio.value")).nextElementSibling).toHaveTextContent(
        shown(formatters.price.format(2_100)),
      ),
    );
    expect(streamed.selections.size).toBe(1);
  });
});
