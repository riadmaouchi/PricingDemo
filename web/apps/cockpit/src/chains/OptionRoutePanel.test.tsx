import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import type { OptionRouteMessage, OptionRoutingMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { OptionRoutePanel } from "./OptionRoutePanel";

const row: StrikeRow = {
  strike: 60_000,
  callOptionId: "call-1",
  putOptionId: "put-1",
  call: null,
  put: null,
  moneyness: "at-the-money",
} as StrikeRow;

const route: OptionRouteMessage = {
  Quantity: "3",
  QuantityWithoutVenue: "0",
  AveragePrice: 1_003,
  FeesInDollars: 54,
  Shares: [
    { Venue: "okx", Quantity: "2", Price: 1_000, FeesInDollars: 36, PremiumCurrencies: ["BTC"] },
    { Venue: "deribit", Quantity: "1", Price: 1_009, FeesInDollars: 18, PremiumCurrencies: ["BTC", "USDC"] },
  ],
};

function renderPanel(answer: OptionRoutingMessage | null, shownRow: StrikeRow | null = row) {
  const readRoute = vi.fn(async () => answer);
  render(
    <QueryClientProvider client={new QueryClient()}>
      <OptionRoutePanel row={shownRow} underlyingSymbol="BTC" expiryDate="2026-12-25" readRoute={readRoute} />
    </QueryClientProvider>,
  );
  return readRoute;
}

function open() {
  const panel = screen.getByRole<HTMLDetailsElement>("group");
  panel.open = true;
  fireEvent(panel, new Event("toggle"));
}

afterEach(cleanup);

describe("OptionRoutePanel", () => {
  it("asks nothing while closed, then shows the split and the gain over the best single venue", async () => {
    const best = { ...route, Shares: route.Shares.slice(1) };
    const readRoute = renderPanel({ Route: route, BestSingleVenue: best, SavedInDollars: 7.5 });
    expect(readRoute).not.toHaveBeenCalled();

    open();

    expect(await screen.findAllByRole("listitem")).toHaveLength(2);
    expect(screen.getAllByRole("listitem")[1]).toHaveTextContent(/deribit.*1.*009,00.*18,00.*BTC, USDC/);
    expect(screen.getByText(/deribit.*7,50/)).toBeInTheDocument();
    expect(readRoute).toHaveBeenCalledWith({
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      optionId: "call-1",
      isToBuy: true,
      quantity: "1",
    });
  });

  it("follows the right, the side and the quantity, and tells what no venue can take", async () => {
    const partial = { ...route, QuantityWithoutVenue: "2.5" };
    const readRoute = renderPanel({ Route: partial, BestSingleVenue: null, SavedInDollars: null });
    open();
    fireEvent.change(screen.getByLabelText(i18next.t("optionRoute.right")), { target: { value: "put" } });
    fireEvent.change(screen.getByLabelText(i18next.t("optionRoute.side")), { target: { value: "sell" } });
    fireEvent.change(screen.getByLabelText(i18next.t("optionRoute.quantity")), { target: { value: "5,5" } });

    await waitFor(() =>
      expect(readRoute).toHaveBeenLastCalledWith(
        expect.objectContaining({ optionId: "put-1", isToBuy: false, quantity: "5.5" }),
      ),
    );
    expect(await screen.findByText(/^2,5/)).toBeInTheDocument();
    expect(screen.queryByText(/gain/)).not.toBeInTheDocument();
  });

  it("says when no route is known and shows nothing without a strike", async () => {
    const readRoute = renderPanel(null);
    open();
    await waitFor(() => expect(readRoute).toHaveBeenCalled());
    expect(screen.getByText(i18next.t("optionRoute.none"))).toBeInTheDocument();
    cleanup();

    renderPanel(null, null);
    expect(screen.queryByRole("group")).not.toBeInTheDocument();
  });

  it("does not ask for a quantity that cannot be read", async () => {
    const readRoute = renderPanel(null);
    fireEvent.change(screen.getByLabelText(i18next.t("optionRoute.quantity"), { selector: "input" }), {
      target: { value: "many" },
    });
    open();

    expect(screen.getByText(i18next.t("optionRoute.none"))).toBeInTheDocument();
    expect(readRoute).not.toHaveBeenCalled();
  });
});
