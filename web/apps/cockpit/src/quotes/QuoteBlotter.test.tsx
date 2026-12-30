import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import type { BrowserAlertPermission, BrowserAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import type { readClientMarkOuts } from "./clientMarkOuts";
import { focusRequest } from "./inboxFocus";
import { QuoteBlotter } from "./QuoteBlotter";
import { readTraderAlerts, traderAlertStorageKey } from "./traderAlerts";

const formatters = formattersFor("fr");
const shown = (text: string) => text.replace(/\s+/g, " ");
const openDesk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [],
  NetVegaPerVolatilityPoint: "0",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "250000",
  WorstStressLoss: "0",
  MaximumStressLoss: "5000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  AwaitedHedges: null,
  PresentTraders: null,
  SignsAs: null,
  AbsenceHaltAtUnixMilliseconds: null,
  LiftedHalts: [],
  LimitRaises: [],
  Hedges: null,
};

const browserWithoutAlerts: BrowserAlerts = {
  permission: () => "unsupported",
  requestPermission: async () => "unsupported",
  show: () => {},
};

const noMarkOut = async () => [];

function blotterClient(
  desk: DeskQuotingMessage = openDesk,
  alerts: BrowserAlerts = browserWithoutAlerts,
  readMarkOuts: typeof readClientMarkOuts = noMarkOut,
  chime: () => void = () => {},
  clientTiers: { ClientId: string; Tier: string }[] = [],
) {
  let blotter: ((views: QuoteStreamMessage[]) => void) | null = null;
  const stopWatching = vi.fn();
  const client = {
    requestStream: vi.fn(async () => quoteStream()),
    watchStream: vi.fn(() => () => {}),
    accept: vi.fn(async () => ({
      IsAccepted: true,
      Rejection: null,
      TradeId: "trade-1",
      Price: "3615",
      AcceptableQuantity: null,
    })),
    acceptPart: vi.fn(async () => ({
      IsAccepted: true,
      Rejection: null,
      TradeId: "trade-1",
      Price: "3615",
      AcceptableQuantity: null,
    })),
    cancel: vi.fn(async () => {}),
    watchBlotter: vi.fn((onViews: (views: QuoteStreamMessage[]) => void) => {
      blotter = onViews;
      return stopWatching;
    }),
    adjustAutomaticPricing: vi.fn(async () => {}),
    shiftVolatility: vi.fn(async () => {}),
    priceManually: vi.fn(async () => {}),
    priceByLeg: vi.fn(async () => {}),
    pull: vi.fn(async () => {}),
    resume: vi.fn(async () => {}),
    reject: vi.fn(async () => {}),
    requestStrategy: vi.fn(async () => quoteStream()),
    haltQuoting: vi.fn(async () => 3),
    resumeQuoting: vi.fn(async () => {}),
    askLimitRaise: vi.fn(async () => null),
    approveLimitRaise: vi.fn(async () => null),
    endLimitRaise: vi.fn(async () => null),
    describeDesk: vi.fn(async () => desk),
    reportPresence: vi.fn(async () => {}),
    takeOn: vi.fn(async () => {}),
    handOver: vi.fn(async () => {}),
    release: vi.fn(async () => {}),
    describeAutoPricingRules: vi.fn(async () => ({
      Rules: [],
      IsFromConfiguration: true,
      ChangedBy: null,
      ChangedAtUnixMilliseconds: null,
      ClientTiers: clientTiers,
    })),
    setAutoPricingRules: vi.fn(async () => null),
    setClientTier: vi.fn(async () => null),
    hedge: vi.fn(async () => ({ IsExecuted: false, Refusal: "NoVenuePrice", Hedge: null })),
    startParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    describeParentOrders: vi.fn(async () => []),
    stopOwnParentOrder: vi.fn(),
    describeDeskParentOrders: vi.fn(async () => []),
    pauseParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    resumeParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    stopParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    startHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    pauseHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    resumeHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    cancelHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    describeHedgeOrders: vi.fn(async () => []),
    describeDeskStress: vi.fn(),
    describeValueAtRisk: vi.fn(),
    describeHedgeResult: vi.fn(),
    proposeStressHedges: vi.fn(),
    describeTradeRisk: vi.fn(async () => null),
    estimateHedgeCost: vi.fn(async () => ({ AtOnce: null, OverTime: null })),
  } satisfies QuoteRequestClient;
  const view = render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <QuoteBlotter alerts={alerts} readMarkOuts={readMarkOuts} chime={chime} />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return { client, stopWatching, view, pushBlotter: (views: QuoteStreamMessage[]) => act(() => blotter?.(views)) };
}

const blotter = () => screen.getByRole("region", { name: i18next.t("blotter.title") });
const detail = () => screen.getByRole("complementary", { name: i18next.t("blotter.detail") });
const rowOf = (requestId: string) => document.querySelector(`tr[data-request-id="${requestId}"]`) as HTMLElement;
const cellsOf = (requestId: string) => within(rowOf(requestId)).getAllByRole("cell");

describe("quote blotter", () => {
  it("leaves the halt and the exposure of the desk to the risk strip shown above it", async () => {
    const describeDesk = vi.fn(async () => ({
      ...openDesk,
      IsHalted: true,
      HaltedBy: "alice",
      Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "1000" }],
    }));
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <QuoteRequestClientContext.Provider
          value={
            {
              describeDesk,
              watchBlotter: () => () => {},
              describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [] }),
            } as unknown as QuoteRequestClient
          }
        >
          <QuoteBlotter alerts={browserWithoutAlerts} readMarkOuts={noMarkOut} chime={() => {}} steersTheDesk={false} />
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );
    await act(async () => {
      await describeDesk.mock.results[0]?.value;
    });

    expect(screen.queryByText(/alice/)).not.toBeInTheDocument();
    expect(screen.queryByText(/BTC/)).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: i18next.t("blotter.resumeQuoting") })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: i18next.t("blotter.haltOpen") })).not.toBeInTheDocument();
  });

  it("names its columns and stops watching the requests when it leaves the desk", () => {
    const { pushBlotter, stopWatching, view } = blotterClient();
    pushBlotter([quoteStream()]);

    expect(screen.getByRole("heading", { level: 2, name: i18next.t("blotter.title") })).toHaveClass("panel-title");
    expect(document.querySelector(".quote-blotter-header p")).toBeNull();
    expect(
      within(blotter())
        .getAllByRole("columnheader")
        .slice(0, 9)
        .map((header) => header.textContent),
    ).toEqual(
      ["client", "option", "quantity", "status", "timeLeft", "bid", "ask", "theoretical", "edge"].map((column) =>
        i18next.t(`blotter.${column}`),
      ),
    );

    view.unmount();

    expect(stopWatching).toHaveBeenCalledOnce();
  });

  it("shows each request with its client, option, quantity, prices and automatic pricing", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ Quantity: "12.5", HalfSpreadInTicks: 3, SkewInTicks: -1 })]);

    const [client, option, quantity, status, timeLeft, bid, ask, theoretical, edge] = cellsOf("request-1");
    expect(client).toHaveTextContent("trader-1");
    expect(client).toHaveAttribute("title", "trader-1");
    expect(option?.textContent).toBe(`BTC 25 déc. 26 ${formatters.strike.format(60_000)} C`);
    expect(quantity?.textContent).toBe(formatters.amount.format(12.5));
    expect(status).toHaveTextContent(i18next.t("quotes.status.Streaming"));
    expect(within(status as HTMLElement).getByText(i18next.t("quotes.status.Streaming"))).toHaveAttribute(
      "data-variant",
      "default",
    );
    expect(bid?.textContent).toBe(formatters.price.format(3_590));
    expect(ask?.textContent).toBe(formatters.price.format(3_615));
    expect(theoretical?.textContent).toBe(formatters.price.format(3_601.3));
    expect(timeLeft?.textContent).toMatch(/^\d+ s$/);
    expect(edge?.textContent).toBe(
      `${formatters.ticks.format(2.3)} / ${formatters.ticks.format(2.7)} ${i18next.t("blotter.automatic", { halfSpread: 3, skew: -1 })}`,
    );
    expect(edge?.querySelector(".blotter-pricing")).toHaveTextContent(
      shown(i18next.t("blotter.automatic", { halfSpread: 3, skew: -1 })),
    );
    expect(rowOf("request-1")).toHaveAttribute("data-state", "open");
    expect(rowOf("request-1")).toHaveClass("blotter-row", "blotter-row--open");
  });

  it("shows in the workbench how far my price is from the desk fair and from the market, and warns when it crosses the market", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ Bid: "3590", Ask: "3615", ScreenBid: "3595", ScreenAsk: "3625", TheoreticalValue: 3_601 }),
    ]);

    const against = screen.getByRole("region", { name: i18next.t("blotter.againstTheMarket") });
    const ticks = (value: number) => i18next.t("blotter.ticks", { value: formatters.ticks.format(value) });
    expect(against).toHaveTextContent(
      shown(`${i18next.t("blotter.bid")} ${ticks(2.2)} · ${i18next.t("blotter.ask")} ${ticks(2.8)}`),
    );
    expect(against).toHaveTextContent(
      shown(`${i18next.t("blotter.bid")} ${ticks(-1)} · ${i18next.t("blotter.ask")} ${ticks(2)}`),
    );
    expect(within(against).queryByRole("alert")).toBeNull();

    pushBlotter([quoteStream({ Bid: "3630", Ask: "3640", ScreenBid: "3595", ScreenAsk: "3625" })]);

    expect(
      within(screen.getByRole("region", { name: i18next.t("blotter.againstTheMarket") })).getByRole("alert"),
    ).toHaveTextContent(i18next.t("blotter.throughTheMarket"));
  });

  it("shows a settled request with dashes, its trade or its rejection, and a manual price", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        RequestId: "traded",
        Status: "Accepted",
        Bid: null,
        Ask: null,
        TheoreticalValue: 0,
        TradeSide: "Buy",
        TradePrice: "3615",
        Right: "Put",
        Mode: "Manual",
      }),
      quoteStream({ RequestId: "rejected", Status: "Rejected", RejectionReason: "Size too large" }),
      quoteStream({ RequestId: "rejected-silently", Status: "Rejected", RejectionReason: null }),
    ]);

    const [, option, , status, timeLeft, bid, ask, theoretical, edge] = cellsOf("traded");
    expect(rowOf("traded")).toHaveAttribute("data-state", "settled");
    expect(option?.textContent).toMatch(/ P$/);
    expect(within(status as HTMLElement).getByText(i18next.t("quotes.status.Accepted"))).toHaveAttribute(
      "data-variant",
      "secondary",
    );
    expect(status?.querySelector(".blotter-trade")?.textContent).toBe(
      ` ${i18next.t("quotes.side.Buy")} ${formatters.price.format(3_615)}`,
    );
    expect([
      timeLeft?.textContent,
      bid?.textContent,
      ask?.textContent,
      theoretical?.textContent,
      edge?.textContent,
    ]).toEqual(["—", "—", "—", "—", `— / — ${i18next.t("blotter.manual")}`]);
    expect(rowOf("traded")).toHaveClass("blotter-row--settled");
    expect(edge?.querySelector(".blotter-pricing")?.textContent).toBe(i18next.t("blotter.manual"));

    expect(cellsOf("rejected")[3]?.querySelector(".blotter-trade")?.textContent).toBe(" Size too large");
    expect(cellsOf("rejected")[3]?.querySelector(".blotter-trade")).toHaveAttribute("title", "Size too large");
    expect(cellsOf("rejected-silently")[3]?.querySelector(".blotter-trade")).toBeNull();
  });

  it("shows no trade for a request without a trade price", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ Status: "Accepted", TradeSide: "Sell", TradePrice: null })]);

    expect(cellsOf("request-1")[3]?.querySelector(".blotter-trade")).toBeNull();
  });

  it("tells the trader a request is delta hedged, then the hedge leg its trade carries", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ HedgesDelta: true })]);

    expect(within(detail()).getByText(i18next.t("quotes.deltaHedge.pending"))).toBeInTheDocument();

    pushBlotter([
      quoteStream({
        HedgesDelta: true,
        Status: "Accepted",
        TradeSide: "Sell",
        TradePrice: "3590",
        DeltaHedge: { Side: "Sell", Units: "1.25", Price: "60000" },
      }),
    ]);

    expect(detail().querySelector(".delta-hedge-line")).toHaveTextContent(
      `${i18next.t("quotes.deltaHedge.sides.Sell")} 1,25 BTC`,
    );
  });

  it("offers to price a package by leg, and a single option only as a whole", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        StrategyName: "Call spread",
        Legs: [
          { OptionId: "low", Strike: "60000", Right: "Call", Ratio: 1, Direction: "Buy", ExpiryDate: null },
          { OptionId: "high", Strike: "65000", Right: "Call", Ratio: 1, Direction: "Sell", ExpiryDate: null },
        ],
      }),
    ]);
    expect(within(detail()).getByRole("form", { name: i18next.t("blotter.byLeg.title") })).toBeInTheDocument();

    pushBlotter([quoteStream({})]);
    expect(within(detail()).queryByRole("form", { name: i18next.t("blotter.byLeg.title") })).toBeNull();
  });

  it("describes a strategy by its legs, in the table and in the detail", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        StrategyName: "Call spread",
        Legs: [
          { OptionId: "low", Strike: "60000", Right: "Call", Ratio: 1, Direction: "Buy", ExpiryDate: null },
          { OptionId: "high", Strike: "65000", Right: "Call", Ratio: 1, Direction: "Sell", ExpiryDate: null },
        ],
      }),
    ]);

    const option = cellsOf("request-1")[1] as HTMLElement;
    expect(option).toHaveTextContent("BTC 25 déc. 26 Call spread");
    expect(option.querySelector(".blotter-legs")?.textContent).toContain(formatters.strike.format(65_000));
    expect(detail().querySelector(".request-detail-option .blotter-legs")).not.toBeNull();
  });

  it("selects the request the trader opens, else the first open one, else the first one", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ RequestId: "settled", Status: "Expired" }),
      quoteStream({ RequestId: "open", ClientId: "client-2" }),
    ]);

    expect(rowOf("open")).toHaveAttribute("aria-selected", "true");
    expect(rowOf("settled")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.settledToday", { count: 1 }) }));
    expect(rowOf("settled")).toHaveAttribute("aria-selected", "false");

    fireEvent.click(within(rowOf("settled") as HTMLElement).getByRole("button"));

    expect(rowOf("settled")).toHaveAttribute("aria-selected", "true");
    expect(within(detail()).getByText(i18next.t("blotter.settled"))).toHaveClass("panel-hint");
    expect(within(detail()).queryByRole("button", { name: i18next.t("blotter.widen") })).toBeNull();
    expect(within(detail()).getByText(i18next.t("quotes.status.Expired"))).toHaveAttribute("data-variant", "secondary");
  });

  it("selects the request picked elsewhere, the command palette, even behind the filter", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ RequestId: "first", ClientId: "client-1" }),
      quoteStream({ RequestId: "picked", ClientId: "client-2" }),
    ]);
    expect(rowOf("first")).toHaveAttribute("aria-selected", "true");

    act(() => focusRequest("picked"));

    expect(rowOf("picked")).toHaveAttribute("aria-selected", "true");
    expect(rowOf("first")).toHaveAttribute("aria-selected", "false");

    fireEvent.click(within(rowOf("first")).getByRole("button"));
    expect(rowOf("first")).toHaveAttribute("aria-selected", "true");
  });

  it("selects the first settled request when none is open", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ RequestId: "first", Status: "Expired" }),
      quoteStream({ RequestId: "second", Status: "Cancelled" }),
    ]);

    expect(rowOf("first")).toHaveAttribute("aria-selected", "true");
  });

  it("keeps the requests settled today in a collapsed section under the open ones, the oldest deadline first", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ RequestId: "traded", Status: "Accepted" }),
      quoteStream({ RequestId: "later", ExpiresAtUnixMilliseconds: Date.now() + 90_000 }),
      quoteStream({ RequestId: "sooner", ExpiresAtUnixMilliseconds: Date.now() + 30_000 }),
      quoteStream({
        RequestId: "yesterday",
        Status: "Expired",
        Decisions: [{ AtUnixMilliseconds: Date.now() - 86_400_000, DecidedBy: "ada", Kind: "Expired", Detail: "" }],
      }),
    ]);
    const shownRows = () =>
      Array.from(document.querySelectorAll("tr[data-request-id]"), (row) => row.getAttribute("data-request-id"));
    const toggle = screen.getByRole("button", { name: i18next.t("blotter.settledToday", { count: 1 }) });

    expect(shownRows()).toEqual(["sooner", "later"]);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("searchbox")).toBeNull();

    fireEvent.click(toggle);

    expect(toggle).toHaveAttribute("aria-expanded", "true");
    expect(shownRows()).toEqual(["sooner", "later", "traded"]);

    fireEvent.click(toggle);

    expect(shownRows()).toEqual(["sooner", "later"]);
  });

  it("finds a settled request by its client, its option or its status, and says how many it found", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ RequestId: "acme", Status: "Accepted", ClientName: "Acme Capital", UnderlyingSymbol: "BTC" }),
      quoteStream({ RequestId: "ether", Status: "Expired", ClientName: "Zeta Fund", UnderlyingSymbol: "ETH" }),
    ]);
    const shownRows = () =>
      Array.from(document.querySelectorAll("tr[data-request-id]"), (row) => row.getAttribute("data-request-id"));
    const search = screen.getByRole("searchbox", { name: i18next.t("blotter.searchSettled") });

    expect(shownRows()).toEqual(["acme", "ether"]);

    fireEvent.change(search, { target: { value: "zeta eth" } });
    expect(shownRows()).toEqual(["ether"]);
    expect(screen.getByText(i18next.t("blotter.settledMatches", { count: 1 }))).toHaveClass("panel-hint");

    fireEvent.change(search, { target: { value: i18next.t("quotes.status.Accepted") } });
    expect(shownRows()).toEqual(["acme"]);

    fireEvent.change(search, { target: { value: "sol" } });
    expect(shownRows()).toEqual([]);
    expect(screen.getByText(i18next.t("blotter.settledMatches", { count: 0 }))).toBeInTheDocument();
  });

  it("opens the settled section by itself when a settled request is picked elsewhere", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ RequestId: "open" }), quoteStream({ RequestId: "settled", Status: "Accepted" })]);
    expect(rowOf("settled")).toBeNull();

    act(() => focusRequest("settled"));

    expect(rowOf("settled")).toHaveAttribute("aria-selected", "true");
  });

  it("filters the open requests and keeps the filter when the trader clicks it again", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ RequestId: "settled", Status: "Expired" }), quoteStream({ RequestId: "open" })]);
    const openOnly = screen.getByRole("radio", { name: i18next.t("blotter.openOnly") });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.settledToday", { count: 1 }) }));

    fireEvent.click(openOnly);

    expect(rowOf("settled")).toBeNull();
    expect(rowOf("open")).not.toBeNull();

    fireEvent.click(openOnly);

    expect(rowOf("settled")).toBeNull();

    fireEvent.click(screen.getByRole("radio", { name: i18next.t("blotter.all") }));

    expect(rowOf("settled")).not.toBeNull();
  });

  it("says the blotter is empty when the filter hides every request", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ Status: "Expired" })]);

    fireEvent.click(screen.getByRole("radio", { name: i18next.t("blotter.openOnly") }));

    expect(screen.getByText(i18next.t("blotter.empty"))).toHaveClass("panel-hint");
    expect(screen.queryByRole("complementary")).toBeNull();
  });

  it("shows the prices of the selected request, with dashes for a side not quoted", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ Bid: null, TheoreticalValue: 0, ScreenAsk: null })]);

    const prices = Array.from(detail().querySelectorAll(".request-detail-prices dd")).map((price) => price.textContent);
    expect(prices).toEqual(["—", "—", formatters.price.format(3_615)]);
    expect(detail().querySelector(".request-detail-context")?.textContent).toContain(
      `${formatters.price.format(3_600)} / —`,
    );
    expect(detail().querySelector(".request-detail-context")?.textContent).not.toContain(
      shown(i18next.t("blotter.sizeTicks", { bid: 0, ask: 0 })),
    );
  });

  it("names the manual pricing of the selected request and offers to return to automatic", () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ Mode: "Manual" })]);

    expect(detail().querySelector(".request-detail-context")).toHaveTextContent(i18next.t("blotter.manual"));
    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.backToAutomatic") }));

    expect(client.adjustAutomaticPricing).toHaveBeenCalledWith("request-1", 2, 0);
  });

  it("offers no return to automatic pricing on an automatic request", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ Mode: "Automatic" })]);

    expect(within(detail()).queryByRole("button", { name: i18next.t("blotter.backToAutomatic") })).toBeNull();
  });

  it("tightens the spread, skews up and lowers the volatility of the selected request", () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ HalfSpreadInTicks: 3, SkewInTicks: 1 })]);

    expect(
      within(detail())
        .getByRole("group", { name: i18next.t("blotter.spread") })
        .querySelector(".request-stepper-value"),
    ).toHaveTextContent(shown(i18next.t("blotter.halfSpreadTicks", { count: 3 })));
    expect(
      within(detail())
        .getByRole("group", { name: i18next.t("blotter.skew") })
        .querySelector(".request-stepper-label"),
    ).toHaveTextContent(i18next.t("blotter.skew"));
    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.tighten") }));
    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.skewUp") }));
    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.volatilityDown") }));

    expect(client.adjustAutomaticPricing.mock.calls).toEqual([
      ["request-1", 2, 1],
      ["request-1", 2, 2],
    ]);
    expect(client.shiftVolatility).toHaveBeenCalledWith("request-1", -0.5);
  });

  it("keeps the volatility the trader asked for until the request confirms it", () => {
    const { pushBlotter } = blotterClient();
    const shiftedBy = (shift: number) =>
      quoteStream({
        DeskPricing: {
          VolatilityShift: shift,
          PricedWith: [],
          DeskDollarDeltaIfClientBuys: "0",
          DeskVegaIfClientBuys: "0",
        },
      });
    const volatility = () => within(detail()).getByRole("group", { name: i18next.t("blotter.volatilityShift") });
    pushBlotter([shiftedBy(0)]);

    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.volatilityUp") }));
    pushBlotter([shiftedBy(0)]);

    expect(volatility()).toHaveTextContent(
      shown(i18next.t("blotter.volatilityPoints", { points: formatters.volatilityPoints.format(0.5) })),
    );

    pushBlotter([shiftedBy(0.5)]);
    pushBlotter([shiftedBy(1)]);

    expect(volatility()).toHaveTextContent(
      shown(i18next.t("blotter.volatilityPoints", { points: formatters.volatilityPoints.format(1) })),
    );
  });

  it("clears a refused action once the next one succeeds", async () => {
    const { client, pushBlotter } = blotterClient();
    client.pull.mockRejectedValueOnce(new Error("HubException: The desk is halted."));
    pushBlotter([quoteStream()]);

    expect(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.pull")) })).toHaveAttribute(
      "aria-keyshortcuts",
      "X",
    );
    expect(within(detail()).getByLabelText(i18next.t("blotter.rejectionReason"))).toHaveAttribute(
      "aria-keyshortcuts",
      "R",
    );
    fireEvent.click(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.pull")) }));
    expect(await screen.findByRole("alert")).toHaveTextContent("The desk is halted.");
    expect(screen.getByRole("alert")).toHaveClass("quote-notice");

    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.widen") }));

    await waitFor(() => expect(screen.queryByRole("alert")).toBeNull());
  });

  it("resumes a pulled request and shows it streaming before the server confirms it", () => {
    const { client, pushBlotter } = blotterClient();
    client.resume.mockReturnValue(new Promise(() => {}));
    pushBlotter([quoteStream({ Status: "Pulled" })]);

    fireEvent.click(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.resume")) }));

    expect(client.resume).toHaveBeenCalledWith("request-1");
    expect(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.pull")) })).toBeInTheDocument();
    expect(within(detail()).getByText(i18next.t("quotes.status.Streaming"))).toBeInTheDocument();
  });

  it("puts a refused pull back as it was and says why", async () => {
    const { client, pushBlotter } = blotterClient();
    client.pull.mockRejectedValueOnce(new Error("HubException: This stream does not exist."));
    pushBlotter([quoteStream({ Status: "Streaming" })]);

    fireEvent.click(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.pull")) }));

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.pull")) })).toBeInTheDocument();
  });

  it("adds quick clicks on the skew up instead of sending the same value twice, and goes back to the server's on a refusal", async () => {
    const { client, pushBlotter } = blotterClient();
    client.adjustAutomaticPricing.mockReturnValueOnce(new Promise(() => {}));
    client.adjustAutomaticPricing.mockRejectedValueOnce(new Error("HubException: refused"));
    pushBlotter([quoteStream({ HalfSpreadInTicks: 3, SkewInTicks: 0 })]);
    const skew = () =>
      within(detail())
        .getByRole("group", { name: i18next.t("blotter.skew") })
        .querySelector(".request-stepper-value");

    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.skewUp") }));
    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.skewUp") }));

    expect(client.adjustAutomaticPricing.mock.calls).toEqual([
      ["request-1", 3, 1],
      ["request-1", 3, 2],
    ]);
    await waitFor(() => expect(skew()).toHaveTextContent(shown(i18next.t("blotter.skewTicks", { count: 0 }))));
  });

  it("fills the manual prices from a shortcut, which the trader still applies", async () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([quoteStream()]);
    const shortcuts = within(detail()).getByRole("group", { name: i18next.t("blotter.shortcuts.label") });

    fireEvent.click(
      within(shortcuts).getByRole("button", { name: i18next.t("blotter.shortcuts.aroundTheFair", { ticks: 2 }) }),
    );

    expect(within(detail()).getByLabelText(i18next.t("blotter.manualBid"))).toHaveValue("3590");
    expect(within(detail()).getByLabelText(i18next.t("blotter.manualAsk"))).toHaveValue("3615");
    expect(client.priceManually).not.toHaveBeenCalled();

    fireEvent.click(within(shortcuts).getByRole("button", { name: i18next.t("blotter.shortcuts.joinTheMarket") }));
    expect(within(detail()).getByLabelText(i18next.t("blotter.manualAsk"))).toHaveValue("3620");
    fireEvent.click(within(shortcuts).getByRole("button", { name: i18next.t("blotter.shortcuts.improveByATick") }));
    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.applyManual") }));

    await waitFor(() => expect(client.priceManually).toHaveBeenCalledWith("request-1", "3600", "3615"));
  });

  it("quotes manually only with prices the desk can read, on one side or both", async () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([quoteStream()]);
    const bid = within(detail()).getByLabelText(i18next.t("blotter.manualBid"));
    const ask = within(detail()).getByLabelText(i18next.t("blotter.manualAsk"));
    const apply = within(detail()).getByRole("button", { name: i18next.t("blotter.applyManual") });

    expect(bid).toHaveAttribute("placeholder", i18next.t("blotter.bid"));
    expect(ask).toHaveAttribute("placeholder", i18next.t("blotter.ask"));
    expect(bid).toHaveAttribute("inputmode", "decimal");
    expect(apply).toBeDisabled();

    fireEvent.change(bid, { target: { value: "   " } });
    expect(apply).toBeDisabled();

    fireEvent.change(bid, { target: { value: "not a price" } });
    fireEvent.change(ask, { target: { value: "3 620" } });
    expect(apply).toBeDisabled();

    fireEvent.change(bid, { target: { value: "" } });
    expect(apply).toBeEnabled();

    fireEvent.change(ask, { target: { value: "lots" } });
    expect(apply).toBeDisabled();

    fireEvent.change(bid, { target: { value: "3 580" } });
    fireEvent.change(ask, { target: { value: "3 620" } });
    fireEvent.click(apply);

    await waitFor(() => expect(client.priceManually).toHaveBeenCalledWith("request-1", "3580", "3620"));
  });

  it("reports a manual price the request refuses", async () => {
    const { client, pushBlotter } = blotterClient();
    client.priceManually.mockRejectedValue(new Error("HubException: A manual ask is below the desk fair."));
    pushBlotter([quoteStream()]);

    fireEvent.change(within(detail()).getByLabelText(i18next.t("blotter.manualAsk")), { target: { value: "3 000" } });
    fireEvent.click(within(detail()).getByRole("button", { name: i18next.t("blotter.applyManual") }));

    expect(await screen.findByRole("alert")).toHaveTextContent("A manual ask is below the desk fair.");
  });

  it("shows a card of the client of the selected request", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ RequestId: "request-1", ClientId: "client-7" }),
      quoteStream({
        RequestId: "request-2",
        ClientId: "client-7",
        Status: "Accepted",
        TradeSide: "Buy",
        Quantity: "3",
      }),
      quoteStream({ RequestId: "request-3", ClientId: "client-7", Status: "Expired" }),
    ]);

    const card = within(detail()).getByRole("region", {
      name: i18next.t("blotter.clientCard.title", { client: "client-7" }),
    });

    expect(within(card).getByText(i18next.t("blotter.clientCard.sides", { bought: 1, sold: 0 }))).toBeInTheDocument();
    expect(within(card).getByText("50,0 %")).toBeInTheDocument();
  });

  it("names the client of the card by the name it signed in with, and follows the request selected", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({ RequestId: "request-1", ClientId: "ef7d2480-1e00-4cc0", ClientName: "Acme Capital" }),
      quoteStream({ RequestId: "request-2", ClientId: "0b9c11aa-77f2-4e1d", ClientName: null, Status: "Pulled" }),
    ]);
    const cardOf = (client: string) =>
      within(detail()).getByRole("region", { name: i18next.t("blotter.clientCard.title", { client }) });

    const selectRequest = (requestId: string) => {
      const row = screen.getAllByRole("row").find((candidate) => candidate.dataset.requestId === requestId);
      fireEvent.click(within(row as HTMLElement).getAllByRole("button")[0] as HTMLElement);
    };

    selectRequest("request-1");
    expect(within(cardOf("Acme Capital")).getByRole("heading", { level: 4 })).toHaveAttribute(
      "title",
      "ef7d2480-1e00-4cc0",
    );

    selectRequest("request-2");

    expect(within(cardOf("0b9c11aa")).getByRole("heading", { level: 4 })).toHaveAttribute(
      "title",
      "0b9c11aa-77f2-4e1d",
    );
  });

  it("moves between requests with J and K and pulls or resumes the selected one with X, never while typing", () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ RequestId: "request-1" }), quoteStream({ RequestId: "request-2", Status: "Pulled" })]);
    const selectedId = () =>
      screen.getAllByRole("row").find((row) => row.getAttribute("aria-selected") === "true")?.dataset.requestId;
    const first = selectedId();

    fireEvent.keyDown(document, { key: "j" });
    const second = selectedId();
    expect(second).not.toBe(first);
    fireEvent.keyDown(document, { key: "x" });
    fireEvent.keyDown(document, { key: "k" });
    expect(selectedId()).toBe(first);
    fireEvent.keyDown(document, { key: "x" });

    expect(client.resume).toHaveBeenCalledTimes(1);
    expect(client.pull).toHaveBeenCalledTimes(1);
    fireEvent.keyDown(within(detail()).getByLabelText(i18next.t("blotter.manualBid")), { key: "j" });
    expect(selectedId()).toBe(first);
  });

  it("pulls by key at once and adds quick key presses on the skew, as clicks do", () => {
    const { client, pushBlotter } = blotterClient();
    client.pull.mockReturnValue(new Promise(() => {}));
    client.adjustAutomaticPricing.mockReturnValue(new Promise(() => {}));
    pushBlotter([quoteStream({ Status: "Streaming", Mode: "Automatic", HalfSpreadInTicks: 2, SkewInTicks: 0 })]);

    fireEvent.keyDown(document, { key: "ArrowRight" });
    fireEvent.keyDown(document, { key: "ArrowRight" });
    fireEvent.keyDown(document, { key: "x" });

    expect(client.adjustAutomaticPricing.mock.calls).toEqual([
      ["request-1", 2, 1],
      ["request-1", 2, 2],
    ]);
    expect(client.pull).toHaveBeenCalledWith("request-1");
    expect(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.resume")) })).toBeInTheDocument();
  });

  it("moves the volatility of the selected request by a tenth of a point with plus and minus", () => {
    const { client, pushBlotter } = blotterClient();
    client.shiftVolatility.mockReturnValue(new Promise(() => {}));
    pushBlotter([quoteStream({ Status: "Streaming" })]);

    fireEvent.keyDown(document, { key: "+" });
    fireEvent.keyDown(document, { key: "+" });
    fireEvent.keyDown(document, { key: "-" });

    expect(client.shiftVolatility.mock.calls).toEqual([
      ["request-1", 0.1],
      ["request-1", 0.2],
      ["request-1", 0.1],
    ]);
    pushBlotter([quoteStream({ Status: "Streaming", Actions: [] })]);
    fireEvent.keyDown(document, { key: "+" });
    expect(client.shiftVolatility).toHaveBeenCalledTimes(3);
  });

  it("offers the trader only what the server allows on a request, whatever its status says", () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        Status: "Pulled",
        Actions: ["AdjustAutomaticPricing", "PriceManually", "ShiftVolatility"],
      }),
    ]);

    expect(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.resume")) })).toBeDisabled();
    expect(within(detail()).queryByRole("group", { name: i18next.t("blotter.pass") })).not.toBeInTheDocument();
    fireEvent.keyDown(document, { key: "x" });
    expect(client.resume).not.toHaveBeenCalled();
  });

  it("leaves a settled request without any control when the server allows the trader nothing", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ Status: "Streaming", Actions: [] })]);

    expect(within(detail()).getByRole("button", { name: new RegExp(i18next.t("blotter.pull")) })).toBeDisabled();
    expect(within(detail()).queryByRole("group", { name: i18next.t("blotter.pass") })).not.toBeInTheDocument();
  });

  it("moves the selected price by a tick with the side arrows and reaches the manual price and the rejection by key", () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        RequestId: "request-1",
        Status: "Streaming",
        Mode: "Automatic",
        HalfSpreadInTicks: 2,
        SkewInTicks: 0,
      }),
    ]);

    fireEvent.keyDown(document, { key: "ArrowRight" });
    fireEvent.keyDown(document, { key: "ArrowLeft" });
    expect(client.adjustAutomaticPricing.mock.calls).toEqual([
      ["request-1", 2, 1],
      ["request-1", 2, 0],
    ]);

    fireEvent.keyDown(document, { key: "p" });
    expect(document.activeElement).toBe(within(detail()).getByLabelText(i18next.t("blotter.manualBid")));
    fireEvent.keyDown(document.body, { key: "r" });
    expect(document.activeElement).toBe(within(detail()).getByLabelText(i18next.t("blotter.rejectionReason")));
  });

  it("tells the desk position on the option and applies the inventory skew it suggests", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(
        async () =>
          new Response(
            JSON.stringify([
              {
                optionId: quoteStream().OptionId,
                underlyingSymbol: "BTC",
                expiryDate: "2026-12-25",
                strike: 60000,
                right: "Call",
                netQuantity: 15,
                averageOpenPrice: 3000,
                realizedProfitAndLoss: 0,
                tradeCount: 2,
                lastTradedAt: null,
              },
            ]),
            { status: 200 },
          ),
      ),
    );
    const { client, pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ SkewInTicks: 0 })]);

    fireEvent.click(
      await within(detail()).findByRole("button", { name: i18next.t("blotter.applyInventorySkew", { skew: -2 }) }),
    );

    expect(client.adjustAutomaticPricing).toHaveBeenCalledWith("request-1", quoteStream().HalfSpreadInTicks, -2);
    vi.unstubAllGlobals();
  });

  it("passes on a request in one click with a preset reason", async () => {
    const { client, pushBlotter } = blotterClient();
    pushBlotter([quoteStream()]);

    const reasons = screen.getByRole("group", { name: i18next.t("blotter.pass") });
    fireEvent.click(
      within(reasons).getByRole("button", {
        name: `${i18next.t("blotter.pass")} · ${i18next.t("quotes.passReasons.sizeTooLarge")}`,
      }),
    );

    await waitFor(() => expect(client.reject).toHaveBeenCalledWith("request-1", "reason:sizeTooLarge"));
    expect(within(reasons).getAllByRole("button")).toHaveLength(3);
  });

  it("announces a request that arrives after the inbox opened, and counts it in the title while the page is hidden", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([quoteStream({ RequestId: "first" })]);
    const announce = vi.spyOn(toast, "info");
    const hidden = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    document.title = "Pricing Desk";

    pushBlotter([quoteStream({ RequestId: "first" }), quoteStream({ RequestId: "second", ClientId: "client-9" })]);

    expect(announce).toHaveBeenCalledOnce();
    expect(announce.mock.calls[0]?.[0]).toContain("client-9");
    expect(document.title).toBe("(1) Pricing Desk");
    hidden.mockReturnValue("visible");
    act(() => document.dispatchEvent(new Event("visibilitychange")));
    expect(document.title).toBe("Pricing Desk");
    hidden.mockRestore();
    announce.mockRestore();
  });

  it("alerts the browser of a request arriving while the cockpit is hidden, once the trader allowed it", () => {
    let permission: BrowserAlertPermission = "default";
    const alerts = {
      permission: () => permission,
      requestPermission: vi.fn(async () => {
        permission = "granted";
        return permission;
      }),
      show: vi.fn(),
    };
    const { pushBlotter } = blotterClient(openDesk, alerts);
    pushBlotter([quoteStream({ RequestId: "first" })]);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.enableBrowserAlerts") }));
    const hidden = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    pushBlotter([quoteStream({ RequestId: "first" }), quoteStream({ RequestId: "second", ClientId: "client-9" })]);
    hidden.mockRestore();

    expect(alerts.requestPermission).toHaveBeenCalledOnce();
    expect(alerts.show).toHaveBeenCalledOnce();
    expect(alerts.show.mock.calls[0]?.[1]).toContain("client-9");
    expect(alerts.show.mock.calls[0]?.[2]).toBe("second");
  });

  it("chimes when a request arrives once the trader switched the sound on, and never before", () => {
    const chime = vi.fn();
    const { pushBlotter } = blotterClient(openDesk, browserWithoutAlerts, noMarkOut, chime);
    pushBlotter([quoteStream({ RequestId: "first" })]);
    pushBlotter([quoteStream({ RequestId: "first" }), quoteStream({ RequestId: "second" })]);
    expect(chime).not.toHaveBeenCalled();

    const sound = screen.getByRole("button", { name: i18next.t("blotter.arrivalSound") });
    fireEvent.click(sound);
    pushBlotter([
      quoteStream({ RequestId: "first" }),
      quoteStream({ RequestId: "second" }),
      quoteStream({ RequestId: "third" }),
    ]);

    expect(sound).toHaveAttribute("aria-pressed", "true");
    expect(chime).toHaveBeenCalledOnce();
  });

  it("names the tier of each client and how often it traded the prices it was given beside its request", async () => {
    const { pushBlotter } = blotterClient(openDesk, browserWithoutAlerts, noMarkOut, () => {}, [
      { ClientId: "client-1", Tier: "gold" },
    ]);

    pushBlotter([
      quoteStream({ RequestId: "open", ClientId: "client-1" }),
      quoteStream({ RequestId: "traded", ClientId: "client-1", Status: "Accepted" }),
      quoteStream({ RequestId: "lost", ClientId: "client-1", Status: "Expired" }),
      quoteStream({ RequestId: "other", ClientId: "client-2" }),
    ]);

    const row = (requestId: string) => document.querySelector(`[data-request-id="${requestId}"]`) as HTMLElement;
    expect(await within(row("open")).findByText("gold")).toHaveClass("blotter-client-tier");
    expect(
      within(row("open")).getByTitle(i18next.t("blotter.clientCard.hitRatio")).textContent?.replace(/\s/g, " "),
    ).toBe(
      i18next.t("blotter.hitRatioShort", { ratio: formattersFor("fr").volatility.format(0.5) }).replace(/\s/g, " "),
    );
    expect(row("other").querySelector(".blotter-client-tier")).toBeNull();
    expect(row("other").querySelector(".blotter-client-hits")).toBeNull();
  });

  it("keeps the sound and the quiet mode of the trader, and says nothing aloud while quiet", () => {
    window.localStorage.removeItem(traderAlertStorageKey);
    const chime = vi.fn();
    const alerts = { permission: () => "granted" as const, requestPermission: vi.fn(), show: vi.fn() };
    const { pushBlotter } = blotterClient(openDesk, alerts, noMarkOut, chime);
    pushBlotter([quoteStream({ RequestId: "first" })]);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.arrivalSound") }));
    const quiet = screen.getByRole("button", { name: i18next.t("blotter.quietMode") });
    fireEvent.click(quiet);
    const hidden = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    pushBlotter([quoteStream({ RequestId: "first" }), quoteStream({ RequestId: "second" })]);
    hidden.mockRestore();

    expect(quiet).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: i18next.t("blotter.arrivalSound") })).toBeDisabled();
    expect(chime).not.toHaveBeenCalled();
    expect(alerts.show).not.toHaveBeenCalled();
    expect(readTraderAlerts(window.localStorage.getItem(traderAlertStorageKey))).toEqual({ sound: true, quiet: true });
    window.localStorage.removeItem(traderAlertStorageKey);
  });

  it("warns once of a request about to expire, with the sound when it is on", () => {
    window.localStorage.setItem(traderAlertStorageKey, JSON.stringify({ sound: true, quiet: false }));
    const chime = vi.fn();
    const warn = vi.spyOn(toast, "warning");
    const { pushBlotter } = blotterClient(openDesk, browserWithoutAlerts, noMarkOut, chime);
    const expiring = quoteStream({
      RequestId: "expiring",
      ClientId: "client-7",
      ExpiresAtUnixMilliseconds: Date.now() + 10_000,
    });

    pushBlotter([expiring]);
    pushBlotter([expiring]);

    expect(warn).toHaveBeenCalledOnce();
    expect(warn.mock.calls[0]?.[0]).toContain("client-7");
    expect(warn.mock.calls[0]?.[0]).toContain("10");
    expect(chime).toHaveBeenCalledOnce();
    warn.mockRestore();
    window.localStorage.removeItem(traderAlertStorageKey);
  });

  it("rejects only with a reason, and reports a rejection the request refuses", async () => {
    const { client, pushBlotter } = blotterClient();
    client.reject.mockRejectedValue(new Error("HubException: This request is already settled."));
    pushBlotter([quoteStream()]);
    const reason = within(detail()).getByLabelText(i18next.t("blotter.rejectionReason"));
    const reject = within(detail()).getByRole("button", { name: i18next.t("blotter.reject") });

    expect(reason).toHaveAttribute("maxlength", "200");
    expect(reason).toHaveAttribute("placeholder", i18next.t("blotter.rejectionPlaceholder"));
    fireEvent.change(reason, { target: { value: "    " } });
    expect(reject).toBeDisabled();
    fireEvent.submit(reject.closest("form") as HTMLFormElement);
    expect(client.reject).not.toHaveBeenCalled();

    fireEvent.change(reason, { target: { value: "stale market" } });
    fireEvent.click(reject);

    expect(await screen.findByRole("alert")).toHaveTextContent("This request is already settled.");
  });

  it("shows in the detail the last look the desk applies to the request", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        LastLook: { QuoteValidityMilliseconds: 2_000, MarketDataToleranceMilliseconds: 10_000, Hits: [] },
      }),
    ]);

    expect(within(detail()).getByRole("region", { name: i18next.t("blotter.lastLook.title") })).toHaveTextContent(
      i18next.t("blotter.lastLook.noHit"),
    );
  });

  it("shows how long a decision history is and when each decision was taken", () => {
    const { pushBlotter } = blotterClient();
    const at = Date.UTC(2026, 11, 3, 9, 30, 0);
    pushBlotter([
      quoteStream({ Decisions: [{ AtUnixMilliseconds: at, DecidedBy: "ada", Kind: "Pulled", Detail: "" }] }),
    ]);

    const history = detail().querySelector(".blotter-history") as HTMLElement;
    expect(within(history).getByText(i18next.t("blotter.historyTitle"))).toHaveClass("panel-title");
    expect(history.querySelector("time")).toHaveAttribute("dateTime", new Date(at).toISOString());
    expect(history.querySelector("time")?.textContent).toBe(formatters.time.format(at));
    expect(within(history).getByText(i18next.t("blotter.decidedBy", { who: "ada" }))).toHaveClass(
      "blotter-history-author",
    );
    expect(within(history).queryByRole("button")).toBeNull();
  });

  it("reads a preset pass in the history in words, and a reason the trader typed as it was typed", () => {
    const { pushBlotter } = blotterClient();
    const at = Date.UTC(2026, 11, 3, 9, 30, 0);
    pushBlotter([
      quoteStream({
        Status: "Rejected",
        Decisions: [
          { AtUnixMilliseconds: at, DecidedBy: "ada", Kind: "Rejected", Detail: "reason:sizeTooLarge" },
          { AtUnixMilliseconds: at + 1, DecidedBy: "ada", Kind: "Pulled", Detail: "reason:as typed" },
        ],
      }),
    ]);

    const history = detail().querySelector(".blotter-history") as HTMLElement;
    expect(history).toHaveTextContent(i18next.t("quotes.passReasons.sizeTooLarge"));
    expect(history).not.toHaveTextContent("reason:sizeTooLarge");
    expect(history).toHaveTextContent("reason:as typed");
  });

  it("names the leg a request was priced with and the parameters it read", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        DeskPricing: {
          DeskDollarDeltaIfClientBuys: "0",
          DeskVegaIfClientBuys: "0",
          VolatilityShift: 0,
          PricedWith: [
            {
              OptionId: "option-1",
              TheoreticalValue: 3_621.3,
              ModelVolatility: 0.52,
              Vega: 1_000,
              Forward: 60_400,
              SpotPrice: 60_000,
              ParametersVersion: 9,
              VolatilitySource: "Parameters",
              CarrySource: "Forced",
              MarketTheoreticalValue: 3_601.3,
              DeskMarksVersion: 0,
              ScreenBid: null,
              ScreenAsk: null,
            },
          ],
        },
      }),
    ]);

    const pricedWith = within(detail()).getByRole("region", { name: i18next.t("blotter.pricedWith") });
    expect(
      within(pricedWith)
        .getAllByRole("columnheader")
        .map((header) => header.textContent),
    ).toEqual([
      i18next.t("blotter.pricedOption"),
      i18next.t("blotter.theoretical"),
      i18next.t("blotter.pricedScreen"),
      i18next.t("blotter.pricedVolatility"),
      i18next.t("board.forward"),
    ]);
    const leg = within(pricedWith).getByTestId("priced-leg");
    expect(leg).toHaveTextContent(shown(formatters.price.format(3_621.3)));
    expect(leg).toHaveTextContent(shown(formatters.price.format(60_400)));
    expect(within(pricedWith).getByText(i18next.t("blotter.pricedParameters", { version: 9 }))).toHaveClass(
      "pricing-parameters-author",
    );
  });

  it("shows the screen each leg was priced against and the desk edge of a trade against the screen mid", () => {
    const { pushBlotter } = blotterClient();
    pushBlotter([
      quoteStream({
        Status: "Accepted",
        TradeSide: "Sell",
        TradePrice: "3598",
        ScreenMidAtTrade: "3605",
        DeskPricing: {
          DeskDollarDeltaIfClientBuys: "0",
          DeskVegaIfClientBuys: "0",
          VolatilityShift: 0,
          PricedWith: [
            {
              OptionId: "option-1",
              TheoreticalValue: 3_601.3,
              ModelVolatility: 0.52,
              Vega: 1_000,
              Forward: 60_400,
              SpotPrice: 60_000,
              ParametersVersion: 9,
              VolatilitySource: "Smile",
              CarrySource: "PutCallParity",
              MarketTheoreticalValue: 3_601.3,
              DeskMarksVersion: 0,
              ScreenBid: "3590",
              ScreenAsk: "3620",
            },
          ],
        },
      }),
    ]);

    const pricedWith = within(detail()).getByRole("region", { name: i18next.t("blotter.pricedWith") });
    expect(within(pricedWith).getByTestId("priced-leg")).toHaveTextContent(
      shown(`${formatters.price.format(3_590)} / ${formatters.price.format(3_620)}`),
    );
    const edge = within(pricedWith).getByText(
      shown(
        i18next.t("blotter.tradeAgainstScreenMid", {
          mid: formatters.price.format(3_605),
          edge: `+${formatters.price.format(7)}`,
        }),
      ),
      { normalizer: shown },
    );
    expect(edge).toHaveAttribute("data-sign", "1");
  });

  it("tells a trade bought above the screen mid as an edge for the desk, one at the mid as none, and nothing without a mid", () => {
    const { pushBlotter } = blotterClient();
    const edgeShown = () => document.querySelector(".request-trade-against-mid");
    const deskPricing = {
      DeskDollarDeltaIfClientBuys: "0",
      DeskVegaIfClientBuys: "0",
      VolatilityShift: 0,
      PricedWith: [
        {
          OptionId: "option-1",
          TheoreticalValue: 3_601.3,
          ModelVolatility: 0.52,
          Vega: 1_000,
          Forward: 60_400,
          SpotPrice: 60_000,
          ParametersVersion: 9,
          VolatilitySource: "Smile",
          CarrySource: "PutCallParity",
          MarketTheoreticalValue: 3_601.3,
          DeskMarksVersion: 0,
          ScreenBid: "3590",
          ScreenAsk: "3620",
        },
      ],
    };

    pushBlotter([
      quoteStream({
        DeskPricing: deskPricing,
        Status: "Accepted",
        TradeSide: "Buy",
        TradePrice: "3612",
        ScreenMidAtTrade: "3605",
      }),
    ]);
    expect(edgeShown()).toHaveAttribute("data-sign", "1");
    expect(edgeShown()).toHaveTextContent(
      shown(
        i18next.t("blotter.tradeAgainstScreenMid", {
          mid: formatters.price.format(3_605),
          edge: `+${formatters.price.format(7)}`,
        }),
      ),
      { normalizeWhitespace: true },
    );

    pushBlotter([
      quoteStream({
        DeskPricing: deskPricing,
        Status: "Accepted",
        TradeSide: "Buy",
        TradePrice: "3600",
        ScreenMidAtTrade: "3605",
      }),
    ]);
    expect(edgeShown()).toHaveAttribute("data-sign", "-1");

    pushBlotter([
      quoteStream({
        DeskPricing: deskPricing,
        Status: "Accepted",
        TradeSide: "Sell",
        TradePrice: "3605",
        ScreenMidAtTrade: "3605",
      }),
    ]);
    expect(edgeShown()).toHaveAttribute("data-sign", "0");

    pushBlotter([
      quoteStream({
        DeskPricing: deskPricing,
        Status: "Accepted",
        TradeSide: "Sell",
        TradePrice: "3605",
        ScreenMidAtTrade: null,
      }),
    ]);
    expect(edgeShown()).toBeNull();
  });
});

describe("desk exposure", () => {
  it("says the desk holds nothing before its first trade", async () => {
    blotterClient();

    const exposure = await screen.findByRole("region", { name: i18next.t("blotter.exposure") });
    expect(within(exposure).getByText(i18next.t("blotter.noExposure"))).toHaveClass("panel-hint");
    expect(exposure.querySelector(".desk-exposure-total")).toHaveTextContent(
      shown(i18next.t("blotter.netVega", { vega: "0" })),
    );
  });

  it("shows the net dollar delta and vega the desk holds per underlying, rounded to the dollar, and its net vega", async () => {
    blotterClient({
      ...openDesk,
      Exposure: [
        { UnderlyingSymbol: "BTC", DollarDelta: "-90000.4", VegaPerVolatilityPoint: "-180.6" },
        { UnderlyingSymbol: "ETH", DollarDelta: "12000", VegaPerVolatilityPoint: "40" },
      ],
      NetVegaPerVolatilityPoint: "-140.6",
      MaximumNetDollarDeltaPerUnderlying: "5000000",
      MaximumNetVegaPerVolatilityPoint: "250000",
      WorstStressLoss: "0",
      MaximumStressLoss: "5000000",
      LargestExpiryVega: null,
      MaximumNetVegaPerExpiry: "150000",
      LargestNearExpiryLoss: null,
      NearExpiryLossToWarnAt: "100000",
      AwaitedHedges: null,
      PresentTraders: null,
      SignsAs: null,
      AbsenceHaltAtUnixMilliseconds: null,
      LiftedHalts: [],
      LimitRaises: [],
      Hedges: null,
    });

    const exposure = await screen.findByRole("region", { name: i18next.t("blotter.exposure") });
    expect(
      within(exposure)
        .getAllByRole("listitem")
        .map((line) => line.textContent),
    ).toEqual([
      i18next.t("blotter.exposureLine", {
        underlying: "BTC",
        delta: formatters.amount.format(-90_000),
        vega: formatters.amount.format(-181),
      }),
      i18next.t("blotter.exposureLine", {
        underlying: "ETH",
        delta: formatters.amount.format(12_000),
        vega: formatters.amount.format(40),
      }),
    ]);
    expect(exposure.querySelector(".desk-exposure-total")?.textContent).toBe(
      i18next.t("blotter.netVega", { vega: formatters.amount.format(-141) }),
    );
    expect(within(exposure).queryByText(i18next.t("blotter.noExposure"))).toBeNull();
  });
});

describe("desk halt", () => {
  it("keeps the dialog open and the reason typed when the halt is refused", async () => {
    const { client } = blotterClient();
    client.haltQuoting.mockRejectedValue(new Error("HubException: refused"));

    fireEvent.click(await screen.findByRole("button", { name: new RegExp(i18next.t("blotter.haltOpen")) }));
    const dialog = await screen.findByRole("dialog");
    const reason = within(dialog).getByLabelText(i18next.t("blotter.haltReason"));
    fireEvent.change(reason, { target: { value: "venue outage" } });
    fireEvent.click(within(dialog).getByRole("button", { name: i18next.t("blotter.halt") }));

    await waitFor(() => expect(client.haltQuoting).toHaveBeenCalledWith("venue outage"));
    expect(await screen.findByRole("alert", { hidden: true })).toHaveTextContent("refused");
    expect(reason).toHaveValue("venue outage");
  });

  it("halts nothing without a reason", async () => {
    const { client } = blotterClient();

    fireEvent.click(await screen.findByRole("button", { name: new RegExp(i18next.t("blotter.haltOpen")) }));
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText(i18next.t("blotter.haltDescription"))).toBeInTheDocument();
    fireEvent.submit(
      within(dialog)
        .getByRole("button", { name: i18next.t("blotter.halt") })
        .closest("form") as HTMLFormElement,
    );

    expect(client.haltQuoting).not.toHaveBeenCalled();
  });

  it("closes the dialog, empties the reason and counts the prices pulled once the desk is halted", async () => {
    const { client } = blotterClient();
    client.describeDesk.mockResolvedValue({
      IsHalted: true,
      HaltedAtUnixMilliseconds: null,
      HaltedBy: null,
      Reason: null,
      Exposure: [],
      NetVegaPerVolatilityPoint: "0",
      MaximumNetDollarDeltaPerUnderlying: "5000000",
      MaximumNetVegaPerVolatilityPoint: "250000",
      WorstStressLoss: "0",
      MaximumStressLoss: "5000000",
      LargestExpiryVega: null,
      MaximumNetVegaPerExpiry: "150000",
      LargestNearExpiryLoss: null,
      NearExpiryLossToWarnAt: "100000",
      AwaitedHedges: null,
      PresentTraders: null,
      SignsAs: null,
      AbsenceHaltAtUnixMilliseconds: null,
      LiftedHalts: [],
      LimitRaises: [],
      Hedges: null,
    });

    fireEvent.click(await screen.findByRole("button", { name: new RegExp(i18next.t("blotter.haltOpen")) }));
    const dialog = await screen.findByRole("dialog");
    fireEvent.change(within(dialog).getByLabelText(i18next.t("blotter.haltReason")), { target: { value: "risk" } });
    fireEvent.click(within(dialog).getByRole("button", { name: i18next.t("blotter.halt") }));

    const status = await screen.findByRole("status", { hidden: true });
    expect(status.textContent).toBe(
      `${i18next.t("blotter.halted", { by: "?", time: "?", reason: "" })} · ${i18next.t("blotter.haltedCount", { count: 3 })}`,
    );
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(screen.queryByRole("button", { name: new RegExp(i18next.t("blotter.haltOpen")) })).toBeNull();
  });

  it("asks the desk for its state again every three seconds and stops when the blotter leaves", async () => {
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval", "Date"] });
    try {
      const { client, view } = blotterClient();
      expect(client.describeDesk).toHaveBeenCalledTimes(1);

      await act(async () => {
        vi.advanceTimersByTime(3_000);
      });
      expect(client.describeDesk).toHaveBeenCalledTimes(2);

      view.unmount();
      await act(async () => {
        vi.advanceTimersByTime(9_000);
      });
      expect(client.describeDesk).toHaveBeenCalledTimes(2);
    } finally {
      vi.useRealTimers();
    }
  });

  it("keeps the blotter working when the desk state cannot be read", async () => {
    const { client } = blotterClient();
    client.describeDesk.mockRejectedValue(new Error("hub down"));

    expect(await screen.findByRole("button", { name: new RegExp(i18next.t("blotter.haltOpen")) })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).toBeNull();
  });
});

describe("mark-out of the client on its card", () => {
  it("shows what the desk made or lost after the trades of the client over seven days, per horizon", async () => {
    const { pushBlotter } = blotterClient(openDesk, browserWithoutAlerts, async () => [
      { clientId: "client-1", horizonInMilliseconds: 1_000, trades: 2, deskMarkOut: 120.4 },
      { clientId: "client-1", horizonInMilliseconds: 60_000, trades: 1, deskMarkOut: -85 },
      { clientId: "client-2", horizonInMilliseconds: 1_000, trades: 9, deskMarkOut: 900 },
    ]);
    pushBlotter([quoteStream({ ClientId: "client-1" })]);

    const markOut = await within(detail()).findByRole("region", {
      name: i18next.t("blotter.markOut.title", { days: 7 }),
    });

    const horizons = await within(markOut).findAllByRole("definition");
    expect(horizons.map((horizon) => shown(horizon.textContent ?? ""))).toEqual([
      shown(`+${formatters.amount.format(120)}${i18next.t("blotter.markOut.trades", { count: 2 })}`),
      shown(`${formatters.amount.format(-85)}${i18next.t("blotter.markOut.trades", { count: 1 })}`),
    ]);
    expect(horizons[1]?.parentElement).toHaveAttribute("data-sign", "-1");
  });

  it("says no trade of the client was marked out yet", async () => {
    const { pushBlotter } = blotterClient(openDesk, browserWithoutAlerts, async () => []);
    pushBlotter([quoteStream({ ClientId: "client-1" })]);

    expect(await within(detail()).findByText(i18next.t("blotter.markOut.none"))).toBeInTheDocument();
  });
});
