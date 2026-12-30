import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { TakingOverPage } from "../apps/cockpit/src/review/TakingOverPage";

const hour = 3_600_000;
const now = Date.now();
const at = (instant: number) => new Date(instant).toISOString();
const dayIn = (days: number) => at(now + days * 24 * hour).slice(0, 10);

const underlyings = ["BTC", "ETH", "SOL"];

vi.mock("@pricing/desk-kit/chains/optionChainHub", () => ({
  optionChainConnection: { connected: async () => "connection" },
  invokeOnOptionChainHub: async (_connection: unknown, _method: string, underlyingSymbol: string) => [
    {
      UnderlyingSymbol: underlyingSymbol,
      ExpiryDate: dayIn(30),
      AtTheMoneyShift: 1.5,
      SkewShift: -0.25,
      ChangedBy: "alexandra.montgomery",
      BackToTheMarketAtUnixMilliseconds: now + 3 * hour,
    },
  ],
}));

const answers: Record<string, unknown> = {
  "/api/request-history": [{ outcome: "Traded" }, { outcome: "Expired" }],
  "/api/positions/result": underlyings.map((underlyingSymbol) => ({
    underlyingSymbol,
    result: 1_234_567,
    optionsMeasured: 3,
    optionsNotMeasured: 1,
  })),
  "/api/positions/": underlyings.map((underlyingSymbol, index) => ({
    optionId: underlyingSymbol,
    underlyingSymbol,
    expiryDate: dayIn(index + 1),
    strike: 60_000,
    right: "Call",
    netQuantity: -120,
    averageOpenPrice: 1,
    realizedProfitAndLoss: 0,
    tradeCount: 1,
    lastTradedAt: at(now),
  })),
  "/api/pricing-parameters": underlyings.map((underlyingSymbol) => ({ underlyingSymbol })),
  "/api/market-news/economic-events": {
    events: [{ kind: "CentralBankPressConference", scheduledAt: at(now + hour), source: "Fed" }],
    unavailableKinds: [],
  },
  "/api/market-news/venue-announcements": {
    announcements: [
      {
        venue: "Deribit",
        kind: "Maintenance",
        title: "Scheduled upgrade of the matching engine, trading of every option is interrupted for ten minutes",
        link: null,
        publishedAt: at(now),
      },
    ],
    unavailableVenues: [],
  },
};

const client = {
  describeDesk: async () => ({
    IsHalted: false,
    HaltedAtUnixMilliseconds: null,
    Exposure: underlyings.map((UnderlyingSymbol, index) => ({
      UnderlyingSymbol,
      DollarDelta: String((index + 2) * 1_300_000),
      VegaPerVolatilityPoint: "0",
    })),
    NetVegaPerVolatilityPoint: "90000",
    MaximumNetDollarDeltaPerUnderlying: "5000000",
    MaximumNetVegaPerVolatilityPoint: "150000",
    Hedges: [{ ExecutedAtUnixMilliseconds: now, Fees: "1234.5", Shares: [] }],
    LiftedHalts: [],
    WorstStressLoss: "900000",
    MaximumStressLoss: "5000000",
    LargestExpiryVega: null,
    MaximumNetVegaPerExpiry: "150000",
    LargestNearExpiryLoss: null,
    NearExpiryLossToWarnAt: "100000",
  }),
  describeHedgeResult: async () => ({ Result: "-234567", UnderlyingsNotMeasured: [], Underlyings: [] }),
} as unknown as QuoteRequestClient;

afterEach(() => vi.unstubAllGlobals());

it.each([1_280, 400])("tells what changed, whole in %i px", async (width) => {
  vi.stubGlobal("fetch", async (path: string) => {
    const known = Object.keys(answers).find((prefix) => path.startsWith(prefix));
    return known ? Response.json(answers[known]) : new Response(null, { status: 502 });
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <QuoteRequestClientContext.Provider value={client}>
        <div style={{ width }}>
          <TakingOverPage />
        </div>
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );

  const page = await screen.findByRole("region", { name: "Taking over" });
  expect(page.scrollWidth).toBeLessThanOrEqual(page.clientWidth);
  for (const line of screen.getAllByRole("listitem")) {
    expect(line.scrollWidth).toBeLessThanOrEqual(line.clientWidth);
  }
});
