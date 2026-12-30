import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { ReviewView } from "../apps/cockpit/src/review/ReviewView";

const quoting = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "4500000", VegaPerVolatilityPoint: "0" }],
  NetVegaPerVolatilityPoint: "90000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "150000",
  Hedges: [],
  LiftedHalts: [],
  WorstStressLoss: "900000",
  MaximumStressLoss: "5000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
};

const client = {
  describeDesk: async () => quoting,
  describeHedgeResult: async () => ({ Result: "-234567", UnderlyingsNotMeasured: [], Underlyings: [] }),
  describeValueAtRisk: () => Promise.reject(new Error("engine restarting")),
  describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [] }),
  describeDeskParentOrders: async () => [],
  describeHedgeOrders: async () => [],
  watchBlotter: () => () => {},
} as unknown as QuoteRequestClient;

const readings: Record<string, [string, () => Promise<HTMLElement>]> = {
  dayReport: ["Report of the day", () => screen.findByRole("button", { name: "Download (CSV)" })],
  clientProfits: ["Profitability per client", () => screen.findByText("gold-client")],
  rulesReview: ["Pricing rules", async () => (await screen.findAllByRole("region"))[0] as HTMLElement],
};

afterEach(() => vi.unstubAllGlobals());

it.each(Object.keys(readings).flatMap((page) => [1_280, 400].map((width) => [page, width] as const)))(
  "shows the page %s whole in %i px",
  async (page, width) => {
    vi.stubGlobal("fetch", async (path: string) => {
      if (path.startsWith("/api/pricing-parameters")) {
        return Response.json([{ underlyingSymbol: "BTC" }, { underlyingSymbol: "ETH" }]);
      }
      return Response.json(
        path.includes("client-profits")
          ? [
              {
                clientId: "gold-client",
                trades: 1_200,
                measuredTrades: 1_100,
                marginAtTrade: 123_456,
                marketMove: -23_456,
                tradedDollarDelta: 9_876_543,
              },
            ]
          : [],
      );
    });
    render(
      <QueryClientProvider client={new QueryClient()}>
        <QuoteRequestClientContext.Provider value={client}>
          <div style={{ width, height: 800 }}>
            <ReviewView />
          </div>
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );
    const [title, shown] = readings[page] as (typeof readings)[string];
    fireEvent.click(screen.getByRole("radio", { name: title }));
    await shown();

    const view = document.querySelector<HTMLElement>(".paged-view");
    expect(view?.scrollWidth).toBeLessThanOrEqual(view?.clientWidth ?? 0);
  },
);
