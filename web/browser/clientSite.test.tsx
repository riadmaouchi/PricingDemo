import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QuoteTicketsProvider } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { page } from "vitest/browser";
import { ClientDesk } from "../apps/client/src/client/ClientDesk";
import { SimpleChain } from "../apps/client/src/client/SimpleChain";

vi.mock("../apps/client/src/client/spotHistory", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  describeSpotHistory: async () => ({ SampledAtUnixMilliseconds: [], Prices: [], PriceADayBefore: null, Spot: null }),
}));
vi.mock("../apps/client/src/client/atTheMoneyTerms", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  describeAtTheMoneyTerms: async () => [],
}));

const height = 844;
const widths = [360, 390, 1280];
const strikes = [40_000, 50_000, 60_000, 70_000, 80_000];
const now = Date.UTC(2026, 11, 3, 10, 0, 0);

const client = {
  watchStream: () => () => {},
  describeParentOrders: async () => [],
} as unknown as QuoteRequestClient;

function shown(content: ReactNode) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>{content}</QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
}

function pricedBoard() {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      SpotPrice: 60_100,
      Forward: 60_200,
      SpotQuotedAtUnixMilliseconds: now - 1_000,
      ValuedAtUnixMilliseconds: now - 1_000,
      Composition: {
        OptionIds: [...strikes.map((strike) => `c-${strike}`), ...strikes.map((strike) => `p-${strike}`)],
        IsCall: [...strikes.map(() => true), ...strikes.map(() => false)],
        Strikes: [...strikes, ...strikes],
      },
      values: {
        BidPrice: [...strikes, ...strikes].map(() => 12_345.5),
        AskPrice: [...strikes, ...strikes].map(() => 12_355.5),
      },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the board was not applied");
  }
  return application.board;
}

describe("the client site in a real browser", () => {
  beforeEach(() => {
    vi.stubGlobal("fetch", async () => Response.json([]));
    window.history.replaceState(null, "", "/activity");
  });
  afterEach(() => {
    vi.unstubAllGlobals();
    window.history.replaceState(null, "", "/");
  });

  it.each(widths)("shows every section of its menu whole at %i px", async (width) => {
    await page.viewport(width, height);
    shown(
      <ClientDesk
        client={{ subject: "client", displayName: "Client", deskRoles: ["client"] }}
        theme="day"
        preference="day"
        setPreference={() => {}}
      />,
    );

    const menu = await screen.findByRole("navigation", { name: "Navigation" });
    for (const section of within(menu).getAllByRole("button")) {
      const { left, right } = section.getBoundingClientRect();
      expect(left).toBeGreaterThanOrEqual(0);
      expect(right).toBeLessThanOrEqual(width);
      expect(section.scrollWidth).toBeLessThanOrEqual(section.clientWidth);
    }
    expect(document.documentElement.scrollWidth).toBeLessThanOrEqual(width);
  });

  it.each(widths)("keeps the chain and its prices within the page at %i px", async (width) => {
    await page.viewport(width, height);
    shown(
      <QuoteTicketsProvider>
        <div className="client-app">
          <main className="client-main">
            <SimpleChain board={pricedBoard()} now={now} canRequestPrices />
          </main>
        </div>
      </QuoteTicketsProvider>,
    );

    const prices = await screen.findAllByRole("button", { name: /Request a price/ });
    expect(prices).toHaveLength(strikes.length * (width < 640 ? 2 : 4));
    for (const price of prices) {
      expect(price.getBoundingClientRect().right).toBeLessThanOrEqual(width);
      expect(price.scrollWidth).toBeLessThanOrEqual(price.clientWidth);
    }
    expect(document.documentElement.scrollWidth).toBeLessThanOrEqual(width);
  });

  it.each(widths)("keeps the ticket beside the chain or in a sheet at the bottom at %i px", async (width) => {
    await page.viewport(width, height);
    shown(
      <QuoteTicketsProvider>
        <div className="client-app">
          <main className="client-main">
            <SimpleChain board={pricedBoard()} now={now} canRequestPrices />
          </main>
        </div>
      </QuoteTicketsProvider>,
    );
    const prices = await screen.findAllByRole("button", { name: /Request a price/ });
    fireEvent.click(prices[0] as HTMLElement);
    await screen.findByRole("button", { name: "Request a price" });

    const ticket = screen.getByRole("complementary", { name: "Your ticket" }).getBoundingClientRect();
    const chain = screen.getByRole("table").getBoundingClientRect();
    if (width > 990) {
      expect(ticket.left).toBeGreaterThanOrEqual(chain.right);
    } else {
      expect(ticket.bottom).toBe(height);
      expect(ticket.top).toBeGreaterThan(0);
    }
    expect(screen.getByRole("radio", { name: "If I sell" })).toBeChecked();
    expect(document.documentElement.scrollWidth).toBeLessThanOrEqual(width);
  });
});
