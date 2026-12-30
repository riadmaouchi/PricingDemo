import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it } from "vitest";
import { ChainHorizon } from "./ChainHorizon";
import { boardOfAnExpectation, simpleTradeInstant } from "./simpleTradeMarket.testkit";

const call: QuotedOptionRequest = {
  optionId: "c-60000",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
};
const history = { SampledAtUnixMilliseconds: [], Prices: [59_000, 59_500], PriceADayBefore: 59_000, Spot: 60_100 };

function Choices() {
  const { open } = useQuoteTickets();
  const choices: Record<string, QuotedOptionRequest> = {
    buy: { ...call, side: "Buy" },
    sell: { ...call, side: "Sell" },
    elsewhere: { ...call, optionId: "far", expiryDate: "2027-01-29" },
    unpriced: { ...call, optionId: "none", strike: 61_000 },
    straddle: {
      ...call,
      strategy: {
        kind: "Straddle",
        legs: [
          { optionId: "c-60000", strike: 60_000, right: "Call", ratio: 1, direction: "Buy" },
          { optionId: "p-60000", strike: 60_000, right: "Put", ratio: 1, direction: "Buy" },
        ],
      },
    },
  };
  return Object.entries(choices).map(([name, option]) => (
    <button key={name} type="button" onClick={() => open(option)}>
      {name}
    </button>
  ));
}

const draw = (board: TraderBoard = boardOfAnExpectation()) =>
  render(
    <QueryClientProvider client={new QueryClient()}>
      <QuoteTicketsProvider>
        <Choices />
        <ChainHorizon board={board} now={simpleTradeInstant} readSpotHistory={async () => history} />
      </QuoteTicketsProvider>
    </QueryClientProvider>,
  );
const profile = () => document.querySelector(".horizon-gain")?.getAttribute("points");
const choose = (name: string) => fireEvent.click(screen.getByRole("button", { name }));

describe("curve above the chain", () => {
  it("draws the past and the likely range, with nothing to aim at", async () => {
    draw();

    expect(screen.getByRole("figure", { name: i18next.t("simpleTrade.chart") })).toBeInTheDocument();
    await waitFor(() =>
      expect(document.querySelector(".horizon-past")?.getAttribute("points")?.split(" ")).toHaveLength(3),
    );
    expect(screen.queryByRole("slider")).toBeNull();
    expect(profile()).toBe("");
    expect(screen.getByText(i18next.t("simpleTrade.legendOfTheChain"))).toBeInTheDocument();
  });

  it("draws the gain of the option in the ticket on the side chosen, and of a package", () => {
    draw();
    choose("buy");
    const bought = profile();
    choose("sell");
    const sold = profile();
    choose("straddle");

    expect(bought).toMatch(/^50,100 /);
    expect(new Set([bought, sold, profile()]).size).toBe(3);
  });

  it("draws no gain for an option of another chain or without a price", () => {
    draw();
    choose("elsewhere");
    expect(profile()).toBe("");
    choose("unpriced");
    expect(profile()).toBe("");
  });

  it("draws nothing once the chain has expired", () => {
    draw(boardOfAnExpectation({ IsExpired: true }));

    expect(screen.queryByRole("figure")).toBeNull();
  });
});
