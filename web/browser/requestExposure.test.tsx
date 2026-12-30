import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import type { TradeRiskMessage, VenueHealthMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { addCockpitViewMessages } from "../apps/cockpit/src/i18n/cockpitViewMessages";
import { ClientAtAGlance } from "../apps/cockpit/src/quotes/ClientAtAGlance";
import { HedgeOfTheTrade } from "../apps/cockpit/src/quotes/HedgeOfTheTrade";
import { pricedInVolatility } from "../apps/cockpit/src/quotes/quoteUnits.testkit";
import { RequestExposure } from "../apps/cockpit/src/quotes/RequestExposure";

addQuoteMessages();
addCockpitViewMessages();

const ticketWidth = 300;

const before = { WorstLoss: 4_200_000, ResultOfAMoveOnceHedged: -125_000 };

const risk: TradeRiskMessage = {
  IfClientBuys: {
    Before: before,
    After: { WorstLoss: 16_100_000, ResultOfAMoveOnceHedged: -190_500 },
    IsEstimated: true,
    Refusal: "StressLossTooLarge",
  },
  IfClientSells: {
    Before: before,
    After: { WorstLoss: 4_100_000, ResultOfAMoveOnceHedged: -100_500 },
    IsEstimated: false,
    Refusal: null,
  },
};

const desk = {
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-4100000", VegaPerVolatilityPoint: "0" }],
  NetVegaPerVolatilityPoint: "-201000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "250000",
  MaximumStressLoss: "5000000",
} as DeskQuotingMessage;

const request = {
  ...pricedInVolatility({}),
  DeskPricing: {
    VolatilityShift: 0,
    PricedWith: [],
    DeskDollarDeltaIfClientBuys: "-1900000",
    DeskVegaIfClientBuys: "-120000",
  },
};

describe("the risk of a request in the ticket", () => {
  it("shows its longest figures whole in the narrow column of the ticket", async () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <QuoteRequestClientContext.Provider
          value={{ describeTradeRisk: async () => risk } as unknown as QuoteRequestClient}
        >
          <div style={{ width: ticketWidth }}>
            <RequestExposure stream={request} desk={desk} />
          </div>
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("increased")).toBeVisible();
    expect(screen.getByRole("table").getBoundingClientRect().width).toBeLessThanOrEqual(ticketWidth);
  });

  it("shows the hedge of the trade and its cost whole in the same column", async () => {
    const client = {
      describeHedgeOrders: async () => [],
      estimateHedgeCost: async () => ({ AtOnce: 12_345, OverTime: null }),
    } as unknown as QuoteRequestClient;
    const bitcoin = { Venue: "deribit", SpotPrice: 48_750, IsSpotFresh: true } as unknown as VenueHealthMessage;
    render(
      <QueryClientProvider client={new QueryClient()}>
        <QuoteRequestClientContext.Provider value={client}>
          <div style={{ width: ticketWidth }}>
            <HedgeOfTheTrade
              stream={{ ...request, TradeSide: "Buy" }}
              desk={desk}
              onHedged={() => {}}
              readVenueHealth={async () => [bitcoin]}
            />
          </div>
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("costs about 12,345 USD")).toBeVisible();
    const block = screen.getByRole("region", { name: "Hedge this trade" });
    expect(block.scrollWidth).toBeLessThanOrEqual(ticketWidth);
  });

  it("shows the last prices given to the client whole in the same column", async () => {
    vi.stubGlobal("fetch", async () =>
      Response.json([
        {
          requestId: "before",
          legs: [{ optionId: request.Legs[0]?.OptionId, ratio: 1, direction: "Buy" }],
          quantity: 1_250,
          settledAt: "2026-12-01T08:00:00Z",
          outcome: "Cancelled",
          tradeSide: null,
          tradePrice: null,
          lastBid: 13_030.25,
          lastAsk: 13_050.75,
        },
      ]),
    );
    render(
      <QueryClientProvider client={new QueryClient()}>
        <QuoteRequestClientContext.Provider
          value={
            {
              describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [] }),
            } as unknown as QuoteRequestClient
          }
        >
          <div style={{ width: ticketWidth }}>
            <ClientAtAGlance stream={request} streams={[request]} now={Date.parse("2026-12-20T08:00:00Z")} />
          </div>
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("Cancelled")).toBeVisible();
    expect(screen.getByRole("table").getBoundingClientRect().width).toBeLessThanOrEqual(ticketWidth);
    vi.unstubAllGlobals();
  });
});
