import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { page } from "vitest/browser";
import { OptionChainBoard } from "../apps/cockpit/src/chains/OptionChainBoard";
import { packagePricedInVolatility, pricedInVolatility } from "../apps/cockpit/src/quotes/quoteUnits.testkit";
import { TradingStation } from "../apps/cockpit/src/station/TradingStation";

const height = 760;
const railWidth = 56;
const farExpiry = "2099-12-25";
const strikes = Array.from({ length: 40 }, (_, index) => 40_000 + index * 1_000);

function boardOfBitcoin() {
  const optionStrikes = strikes.flatMap((strike) => [strike, strike]);
  const isCall = optionStrikes.map((_, index) => index % 2 === 0);
  const premium = optionStrikes.map((strike, index) =>
    Math.max(120.55, (index % 2 ? 1 : -1) * (strike - 60_000) + 0.55),
  );
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      ExpiryDate: farExpiry,
      Composition: {
        OptionIds: optionStrikes.map((strike, index) => `${strike}-${index % 2}`),
        IsCall: isCall,
        Strikes: optionStrikes,
      },
      values: {
        TheoreticalValue: premium,
        BidPrice: premium,
        AskPrice: premium,
        Delta: isCall.map((call) => (call ? 0.5123 : -0.4877)),
      },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the board was not applied");
  }
  return application.board;
}

function stationShownIn(width: number, request: Partial<ReturnType<typeof quoteStream>> = {}) {
  const client = {
    watchBlotter: (onViews: (views: ReturnType<typeof quoteStream>[]) => void) => {
      onViews(
        ["first", "second", "third"].map((RequestId) => ({
          ...pricedInVolatility({ RequestId, ExpiryDate: farExpiry }),
          ...request,
          RequestId,
        })),
      );
      return () => {};
    },
    describeDesk: async () => ({ IsHalted: false, Exposure: [], Hedges: null, AwaitedHedges: null }),
    describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [] }),
  } as unknown as QuoteRequestClient;
  const board = boardOfBitcoin();
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <div className="terminal" style={{ width, height }}>
          <main className="terminal-main">
            <TradingStation
              board={board}
              underlyingSymbol="BTC"
              followChain={() => {}}
              chainOf={(focus) => (
                <OptionChainBoard
                  board={board}
                  status="streaming"
                  now={0}
                  isFavourite={false}
                  onToggleFavourite={() => {}}
                  focus={focus}
                />
              )}
            />
          </main>
        </div>
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
}

const boxOf = (part: string) => {
  const element = document.querySelector<HTMLElement>(`.trading-station-${part}`);
  if (!element) {
    throw new Error(`the station has no ${part}`);
  }
  return element.getBoundingClientRect();
};

function expectTheWholeTicketPrices() {
  const parts = [
    ...document.querySelectorAll<HTMLElement>(
      ".ticket-prices, .ticket-prices td, .ticket-prices button, .ticket-volatility, .ticket-volatility *",
    ),
  ];
  expect(parts.length).toBeGreaterThan(15);
  expect(parts.filter((part) => part.scrollWidth > part.clientWidth + 1).map((part) => part.textContent)).toEqual([]);
}

async function expectTheWholeChainIn(chain: DOMRect) {
  await waitFor(() => {
    const columns = [...document.querySelectorAll(".ag-header-cell[col-id]")].map((column) =>
      column.getBoundingClientRect(),
    );
    expect(columns).toHaveLength(9);
    expect(Math.max(...columns.map((column) => column.right))).toBeLessThanOrEqual(chain.right + 1);
  });
  const cut = [...document.querySelectorAll<HTMLElement>(".ag-row .ag-cell")].filter(
    (cell) => cell.scrollWidth > cell.clientWidth,
  );
  expect(cut.map((cell) => cell.textContent)).toEqual([]);
}

const callSpread = () =>
  packagePricedInVolatility(
    [
      { optionId: "low", direction: "Buy" },
      { optionId: "high", direction: "Sell", ratio: 2, expiryDate: farExpiry },
    ],
    { ExpiryDate: farExpiry, TheoreticalValue: -3_393.98, Bid: "-3450", Ask: "-3340" },
  );

describe("the trading station in a real browser", () => {
  beforeAll(() => import("../apps/cockpit/src/sheets/PricingSheetView"));
  beforeEach(() => {
    vi.stubGlobal("fetch", async () => Response.json([]));
  });
  afterEach(() => vi.unstubAllGlobals());

  it.each([1440, 1920])("shows calls, strike and puts between the requests and the ticket at %i px", async (width) => {
    await page.viewport(width, height);
    stationShownIn(width - railWidth);
    await screen.findByRole("complementary", { name: "Request detail" });
    await waitFor(() => expect(document.querySelectorAll(".ag-row").length).toBeGreaterThan(5));

    const [requests, chain, ticket, book] = ["requests", "chain", "ticket", "book"].map(boxOf) as [
      DOMRect,
      DOMRect,
      DOMRect,
      DOMRect,
    ];
    expect(requests.right).toBeLessThanOrEqual(chain.left);
    expect(chain.right).toBeLessThanOrEqual(ticket.left);
    expect(ticket.right).toBeLessThanOrEqual(width - railWidth);
    expect(book.top).toBeGreaterThanOrEqual(chain.bottom);
    expect(book.bottom).toBeLessThanOrEqual(height);
    await expectTheWholeChainIn(chain);
    expectTheWholeTicketPrices();
  });

  it("adds the option calculated to the sheet under the chain, and prices the sheet in the ticket", async () => {
    window.localStorage.clear();
    await page.viewport(1440, height);
    stationShownIn(1384);
    const putAtTheMoney = '.row-chosen-call .ag-cell[col-id="put-Delta"]';
    await waitFor(() => expect(document.querySelector(putAtTheMoney)).toBeInTheDocument());
    fireEvent.click(document.querySelector(putAtTheMoney) as HTMLElement);
    fireEvent.click(await screen.findByRole("button", { name: "Add to the sheet" }));

    await waitFor(() => expect(screen.getByLabelText("Strike, row 1")).toHaveValue("60000"));
    expect(screen.getByLabelText("Right, row 1")).toHaveValue("Put");
    const sheet = screen.getByRole("region", { name: "Pricing sheet" });
    expect(sheet.getBoundingClientRect().right).toBeLessThanOrEqual(boxOf("ticket").left);
    expect(document.documentElement.scrollWidth).toBeLessThanOrEqual(1440);

    fireEvent.click(screen.getByRole("button", { name: "Send row 1 to the ticket" }));
    expect(await screen.findByRole("region", { name: "Package of the sheet" })).toBeInTheDocument();
  });

  it("shows the strike of the request, then calculates the option clicked in the chain", async () => {
    await page.viewport(1440, height);
    stationShownIn(1384);
    await waitFor(() => {
      const strike = document.querySelector<HTMLElement>(".row-chosen-call .cell-strike");
      expect(strike?.textContent).toMatch(/60.?000/);
      expect(strike?.getBoundingClientRect().bottom).toBeLessThanOrEqual(boxOf("chain").bottom);
    });
    const cellOf = (side: string) =>
      document.querySelector(`.row-chosen-${side} .ag-cell[col-id="${side}-Delta"]`) as HTMLElement;
    const other = document.querySelector('.row-chosen-call .ag-cell[col-id="put-Delta"]') as HTMLElement;
    expect(getComputedStyle(cellOf("call")).backgroundColor).not.toBe(getComputedStyle(other).backgroundColor);

    fireEvent.click(other);

    const calculator = await screen.findByRole("region", { name: "Price calculator" });
    expect(calculator.querySelector("h2")?.textContent).toMatch(/60.?000 P$/);
    await waitFor(() => expect(document.querySelectorAll(".row-chosen-put")).toHaveLength(1));
    expect(document.querySelectorAll(".row-chosen-call")).toHaveLength(0);
  });

  it.each([1120, 1280, 1399])(
    "puts the requests above the whole chain at %i px, the ticket still beside them",
    async (width) => {
      await page.viewport(width, height);
      stationShownIn(width - railWidth);
      await screen.findByRole("complementary", { name: "Request detail" });

      expect(boxOf("chain").top).toBeGreaterThanOrEqual(boxOf("requests").bottom);
      expect(boxOf("ticket").left).toBeGreaterThanOrEqual(boxOf("chain").right);
      expect(boxOf("ticket").right).toBeLessThanOrEqual(width - railWidth);
      await waitFor(() => expect(document.querySelectorAll(".ag-row").length).toBeGreaterThan(0));
      await expectTheWholeChainIn(boxOf("chain"));
      expectTheWholeTicketPrices();
    },
  );

  it("shows the price of every option of a package without cutting a figure at 1440 px", async () => {
    await page.viewport(1440, height);
    stationShownIn(1440 - railWidth, callSpread());
    await screen.findByRole("form", { name: "Price by leg" });
    fireEvent.click(screen.getAllByRole("button", { name: "Join the market" })[1] as HTMLElement);

    const parts = [...document.querySelectorAll<HTMLElement>(".ticket-legs, .ticket-legs *")];
    expect(parts.length).toBeGreaterThan(20);
    expect(parts.filter((part) => part.scrollWidth > part.clientWidth + 1).map((part) => part.outerHTML)).toEqual([]);
  });
});
