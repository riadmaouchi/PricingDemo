import { chainLayoutStorageKey, defaultChainLayout } from "@pricing/desk-kit/chains/chainLayout";
import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import {
  applyTraderBoardMessage,
  type TraderBoard,
  type TraderBoardMessage,
} from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { screenSettled } from "@pricing/desk-kit/shell/screenSettled.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import type { ReactNode } from "react";

const lazyPanelTimeoutInMilliseconds = 5_000;

type Captured = Record<string, Record<string, unknown> | undefined>;
const captured = vi.hoisted(() => ({}) as Captured);

const capture = (name: string) => (props: Record<string, unknown>) => {
  captured[name] = props;
  return <div data-testid={name}>{props.tools as ReactNode}</div>;
};

vi.mock("@pricing/desk-kit/chains/ChainGrid", () => ({ default: capture("chain-grid") }));
vi.mock("./SmileChart", () => ({ default: capture("smile-chart") }));
vi.mock("./ChainOpportunities", () => ({
  ChainOpportunities: capture("opportunities"),
  CrossVenueArbitrages: capture("arbitrages"),
}));
vi.mock("./OptionInspector", () => ({ OptionInspector: capture("inspector") }));
vi.mock("@pricing/desk-kit/quotes/QuoteTicket", () => ({ QuoteTicket: capture("quote-ticket") }));

await Promise.all([
  import("@pricing/desk-kit/chains/ClosedMarket"),
  import("./SpotIndexMenu"),
  import("./PricingParametersMenu"),
]);
const { OptionChainBoard } = await import("./OptionChainBoard");

const formatters = formattersFor("fr");
const now = Date.UTC(2026, 11, 3, 10, 0, 0);

function boardOf(overrides: Partial<TraderBoardMessage> = {}): TraderBoard {
  const message = traderBoardMessage({
    SpotPrice: 60_100,
    SpotQuotedAtUnixMilliseconds: now - 4_000,
    ValuedAtUnixMilliseconds: now - 2_000,
    PricingParametersVersion: 3,
    Composition: {
      OptionIds: ["c-55", "p-55", "c-60", "p-60", "c-65"],
      IsCall: [true, false, true, false, true],
      Strikes: [55_000, 55_000, 60_000, 60_000, 65_000],
    },
    ...overrides,
  });
  const application = applyTraderBoardMessage(null, message);
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function TicketProbe() {
  const { ticket } = useQuoteTickets();
  return <output data-testid="ticket">{ticket ? JSON.stringify(ticket.option) : ""}</output>;
}

const quoteClient = { cancel: vi.fn(async () => {}) } as unknown as QuoteRequestClient;

function withDesk(children: ReactNode) {
  return (
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={quoteClient}>
        <QuoteTicketsProvider>
          {children}
          <TicketProbe />
        </QuoteTicketsProvider>
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>
  );
}

type BoardProps = Parameters<typeof OptionChainBoard>[0];

function boardView(props: Partial<BoardProps> = {}) {
  const onToggleFavourite = vi.fn();
  const all: BoardProps = {
    board: boardOf(),
    status: "streaming",
    now,
    isFavourite: false,
    onToggleFavourite,
    pricingParametersOf: (underlyingSymbol, expiryDate) =>
      capture("pricing-parameters")({ underlyingSymbol, expiryDate }),
    ...props,
  };
  const view = render(withDesk(<OptionChainBoard {...all} />));
  return {
    onToggleFavourite,
    rerender: (next: Partial<BoardProps>) => view.rerender(withDesk(<OptionChainBoard {...all} {...next} />)),
  };
}

function propsOf(name: string): Record<string, unknown> {
  const props = captured[name];
  if (!props) {
    throw new Error(`${name} was not rendered`);
  }
  return props;
}

const gridProps = () => propsOf("chain-grid");
const inspectedRow = () => propsOf("inspector").row as StrikeRow | null;
const openedTicket = () =>
  JSON.parse(screen.getByTestId("ticket").textContent || "null") as Record<string, unknown> | null;
const tickerValue = (testId: string) => screen.getByTestId(testId).textContent;

beforeAll(async () => {
  await Promise.all([
    import("./OptionInspector"),
    import("@pricing/desk-kit/quotes/QuoteTicket"),
    import("./ChainOpportunities"),
  ]);
});

describe("option chain board", () => {
  it("gives the grid the same list of columns at every move of the market, so it never lays them out again", async () => {
    const { rerender } = boardView();
    await screen.findByTestId("chain-grid");
    const shown = gridProps().shownColumnSets;

    rerender({ board: boardOf({ SpotPrice: 60_180 }) });
    expect(gridProps().shownColumnSets).toBe(shown);
  });

  it("keeps to the smile and a narrow chain in the station, whatever the layout chosen for the chain view", async () => {
    window.localStorage.setItem(
      chainLayoutStorageKey,
      JSON.stringify({ ...defaultChainLayout, isSmileShown: false, columnWidths: { strike: 200 } }),
    );
    const onChooseOption = vi.fn();
    const ofTheChain = { underlyingSymbol: "BTC", expiryDate: "2026-12-25" };
    boardView({
      focus: {
        options: [
          { ...ofTheChain, strike: 60_000, side: "put" },
          { ...ofTheChain, expiryDate: "2027-01-29", strike: 65_000, side: "call" },
        ],
        onChooseOption,
      },
    });

    await screen.findByTestId("chain-grid");
    expect(gridProps()).toMatchObject({
      isNarrow: true,
      shownColumnSets: ["delta"],
      tools: null,
      selectedStrike: null,
    });
    expect(gridProps()).toHaveProperty("chosenOptions", [{ strike: 60_000, side: "put" }]);
    expect(gridProps()).not.toHaveProperty("columnWidths");
    expect(gridProps()).not.toHaveProperty("onRequestQuote");
    expect(await screen.findByTestId("smile-chart")).toBeInTheDocument();
    expect(propsOf("smile-chart")).toHaveProperty("height", 130);
    expect(propsOf("smile-chart")).toHaveProperty("chosenStrikes", [60_000]);
    const choose = gridProps().onChooseOption as (option: { strike: number; side: string }) => void;
    choose({ strike: 65_000, side: "put" });
    expect(onChooseOption).not.toHaveBeenCalled();
    choose({ strike: 65_000, side: "call" });
    expect(onChooseOption).toHaveBeenCalledWith({ ...ofTheChain, strike: 65_000, side: "call" });
    expect(screen.queryByTestId("inspector")).toBeNull();
    window.localStorage.removeItem(chainLayoutStorageKey);
  });

  beforeEach(() => {
    for (const name of Object.keys(captured)) {
      captured[name] = undefined;
    }
    window.localStorage.clear();
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response("[]", { status: 200 })),
    );
  });
  afterEach(() => vi.unstubAllGlobals());

  it("offers no pricing parameters where the host gives none", () => {
    render(
      withDesk(
        <OptionChainBoard
          board={boardOf()}
          status="streaming"
          now={now}
          isFavourite={false}
          onToggleFavourite={vi.fn()}
        />,
      ),
    );

    expect(screen.queryByTestId("pricing-parameters-trigger")).toBeNull();
  });

  it("never shows the desk fair columns to a client, even from a layout saved with them", async () => {
    window.localStorage.setItem(
      chainLayoutStorageKey,
      JSON.stringify({ ...defaultChainLayout, shownColumnSets: ["delta", "deskFair"] }),
    );
    boardView();

    await screen.findByTestId("chain-grid");
    expect(gridProps().shownColumnSets).toEqual(["delta"]);
  });

  it("shows the desk fair columns a trader chose", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async (path: string) =>
        path === "/bff/user"
          ? new Response(JSON.stringify({ name: "Ada", deskRoles: ["trader"] }), { status: 200 })
          : new Response("[]", { status: 200 }),
      ),
    );
    window.localStorage.setItem(
      chainLayoutStorageKey,
      JSON.stringify({ ...defaultChainLayout, shownColumnSets: ["delta", "deskFair"] }),
    );
    boardView();

    await waitFor(() => expect(gridProps().shownColumnSets).toEqual(["delta", "deskFair"]));
  });

  it("waits for the chain, connecting or asking for an expiry", () => {
    const { rerender } = boardView({ board: null, status: "connecting" });

    expect(screen.getByText(i18next.t("board.connecting"))).toBeInTheDocument();

    rerender({ board: null, status: "streaming" });

    expect(screen.getByText(i18next.t("board.pickExpiry"))).toBeInTheDocument();
    expect(captured["chain-grid"]).toBeUndefined();
  });

  it("shows the underlying, the expiry with its countdown, the spot, its freshness and the chain figures", async () => {
    boardView();

    expect(screen.getByText("BTC")).toHaveClass("ticker-symbol");
    expect(document.querySelector(".ticker-expiry")?.textContent).toContain(
      describeExpiry("2026-12-25", formatters.expiry),
    );
    expect(tickerValue("spot-price")).toBe(formatters.price.format(60_100));
    const freshness = screen.getByText(i18next.t("board.fresh", { seconds: 4 }));
    expect(freshness.closest(".ticker-item")).toHaveClass("ticker-item--ok");
    expect(screen.getByText(i18next.t("board.options")).nextElementSibling).toHaveTextContent("5");
    expect(tickerValue("forward")).toBe(formatters.price.format(60_180));
    expect(tickerValue("model-volatility")).toBe(formatters.volatility.format(0.55));
    expect(screen.getByTestId("pricing-parameters-trigger")).toHaveTextContent("v3");
    expect(screen.queryByText(i18next.t("board.expired"))).toBeNull();
    expect(await screen.findByTestId("chain-grid")).toBeInTheDocument();
  });

  it("flags a stale spot, an unknown forward and model volatility, and an expired chain", () => {
    boardView({
      board: boardOf({ IsSpotStale: true, Forward: Number.NaN, ModelVolatility: Number.NaN, IsExpired: true }),
    });

    const stale = screen.getByText(i18next.t("board.stale", { seconds: 4 }));
    expect(stale.closest(".ticker-item")).toHaveClass("ticker-item--alert");
    expect(tickerValue("forward")).toBe("—");
    expect(tickerValue("model-volatility")).toBe("—");
    expect(screen.getByText(i18next.t("board.expired"))).toHaveClass("badge", "badge--alert");
  });

  it("says a board that stopped receiving valuations is frozen, even when its last spot was fresh", () => {
    boardView({ board: boardOf({ ValuedAtUnixMilliseconds: now - 61_000 }) });

    const frozen = screen.getByRole("alert");
    expect(frozen).toHaveTextContent(i18next.t("board.frozen", { seconds: 61 }));
    expect(frozen).toHaveClass("ticker-item--alert");
    expect(screen.queryByText(i18next.t("board.stale", { seconds: 4 }))).not.toBeInTheDocument();
  });

  it("says when a closed index opens instead of calling its last spot stale", async () => {
    boardView({ board: boardOf({ UnderlyingSymbol: "SPX", IsSpotStale: true }) });
    await screenSettled();

    const opening = formatters.appointment.format(Date.UTC(2026, 11, 3, 14, 30));
    expect(screen.getByText(i18next.t("board.closed", { opening }))).toHaveClass("ticker-item");
    expect(screen.queryByText(i18next.t("board.stale", { seconds: 4 }))).not.toBeInTheDocument();
  });

  it("still warns that the board of a closed index is frozen", () => {
    boardView({ board: boardOf({ UnderlyingSymbol: "SPX", ValuedAtUnixMilliseconds: now - 61_000 }) });

    expect(screen.getByRole("alert")).toHaveTextContent(i18next.t("board.frozen", { seconds: 61 }));
  });

  it("marks the chain as a favourite or not and toggles it", () => {
    const { onToggleFavourite, rerender } = boardView({ isFavourite: false });
    const add = screen.getByRole("button", { name: i18next.t("favourites.add") });

    expect(add).toHaveAttribute("aria-pressed", "false");
    fireEvent.click(add);
    expect(onToggleFavourite).toHaveBeenCalledOnce();

    rerender({ isFavourite: true });

    expect(screen.getByRole("button", { name: i18next.t("favourites.remove") })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
  });

  it("shows which way the spot last moved, and keeps it while the spot does not move", () => {
    const { rerender } = boardView();
    const spot = () => screen.getByTestId("spot-price").closest("button");

    expect(spot()).toHaveClass("ticker-spot--flat");

    rerender({ board: boardOf({ SpotPrice: 60_200 }) });
    expect(spot()).toHaveClass("ticker-spot--up");
    expect(tickerValue("spot-price")).toBe(`▲ ${formatters.price.format(60_200)}`);

    rerender({ board: boardOf({ SpotPrice: 60_200, Sequence: 2 }) });
    expect(spot()).toHaveClass("ticker-spot--up");

    rerender({ board: boardOf({ SpotPrice: 59_900 }) });
    expect(spot()).toHaveClass("ticker-spot--down");
    expect(tickerValue("spot-price")).toBe(`▼ ${formatters.price.format(59_900)}`);
  });

  it("gives the grid every strike, inspects the strike nearest the spot and trusts a fresh live market", async () => {
    boardView();
    await screen.findByTestId("chain-grid");

    expect((gridProps().rows as StrikeRow[]).map((row) => row.strike)).toEqual([55_000, 60_000, 65_000]);
    expect(gridProps().selectedStrike).toBe(60_000);
    expect(gridProps().isMarketReliable).toBe(true);
    expect(gridProps().forward).toBe(60_180);
    expect(gridProps().signalThresholdInTicks).toBe(2);
    expect(gridProps().onRequestQuote).toBeUndefined();
    expect(inspectedRow()?.strike).toBe(60_000);
    expect(propsOf("inspector").isMarketReliable).toBe(true);
    expect(propsOf("inspector").onRequestQuote).toBeUndefined();
    expect(propsOf("opportunities").isMarketReliable).toBe(true);
    expect(propsOf("arbitrages").isMarketReliable).toBe(true);
    expect(captured["quote-ticket"]).toBeUndefined();
  });

  it("distrusts the market of a stale spot or an expired chain", async () => {
    const { rerender } = boardView({ board: boardOf({ IsSpotStale: true }) });
    await screen.findByTestId("chain-grid");
    expect(gridProps().isMarketReliable).toBe(false);
    expect(propsOf("inspector").isMarketReliable).toBe(false);
    expect(propsOf("opportunities").isMarketReliable).toBe(false);
    expect(propsOf("arbitrages").isMarketReliable).toBe(false);

    rerender({ board: boardOf({ IsExpired: true }) });
    expect(gridProps().isMarketReliable).toBe(false);
    expect(propsOf("opportunities").isMarketReliable).toBe(false);
  });

  it("inspects the strike the trader picks in the grid or among the opportunities, for this chain only", async () => {
    const { rerender } = boardView();
    await screen.findByTestId("chain-grid");

    act(() => (gridProps().onSelectStrike as (strike: number) => void)(65_000));
    rerender({});
    expect(inspectedRow()?.strike).toBe(65_000);
    expect(gridProps().selectedStrike).toBe(65_000);

    act(() => (propsOf("opportunities").onSelectStrike as (strike: number) => void)(55_000));
    rerender({});
    expect(inspectedRow()?.strike).toBe(55_000);

    act(() => (propsOf("arbitrages").onSelectStrike as (strike: number) => void)(65_000));
    rerender({});
    expect(inspectedRow()?.strike).toBe(65_000);

    rerender({ board: boardOf({ ExpiryDate: "2027-01-29" }) });
    expect(inspectedRow()?.strike).toBe(60_000);
  });

  it("opens a price request on a strike of the grid with the whole chain around it", async () => {
    boardView({ canRequestPrices: true });
    await screen.findByTestId("chain-grid");
    expect(
      await screen.findByTestId("quote-ticket", {}, { timeout: lazyPanelTimeoutInMilliseconds }),
    ).toBeInTheDocument();

    act(() => (gridProps().onRequestQuote as (strike: number, side: "call" | "put") => void)(60_000, "put"));

    expect(openedTicket()).toEqual({
      optionId: "p-60",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 60_000,
      right: "Put",
      chainStrikes: [
        { strike: 55_000, callOptionId: "c-55", putOptionId: "p-55" },
        { strike: 60_000, callOptionId: "c-60", putOptionId: "p-60" },
        { strike: 65_000, callOptionId: "c-65", putOptionId: null },
      ],
    });
  });

  it("opens no price request on a right the chain does not list", async () => {
    boardView({ canRequestPrices: true });
    await screen.findByTestId("chain-grid");

    act(() => (gridProps().onRequestQuote as (strike: number, side: "call" | "put") => void)(65_000, "put"));
    act(() => (gridProps().onRequestQuote as (strike: number, side: "call" | "put") => void)(70_000, "call"));

    expect(openedTicket()).toBeNull();
  });

  it("requests a price on the call of the inspected strike from the inspector", async () => {
    boardView({ canRequestPrices: true });
    await screen.findByTestId("chain-grid");

    act(() => (propsOf("inspector").onRequestQuote as (side: "call" | "put") => void)("call"));

    expect(openedTicket()).toMatchObject({ optionId: "c-60", right: "Call", strike: 60_000 });
  });

  it("offers no price request on an expired chain", async () => {
    boardView({ canRequestPrices: true, board: boardOf({ IsExpired: true }) });
    await screen.findByTestId("chain-grid");

    expect(gridProps().onRequestQuote).toBeUndefined();
    expect(propsOf("inspector").onRequestQuote).toBeUndefined();
  });

  it("shows the side panel again when a price is requested while it is hidden", async () => {
    boardView({ canRequestPrices: true });
    await screen.findByTestId("chain-grid");
    fireEvent.click(screen.getByRole("button", { name: i18next.t("layout.inspector") }));
    expect(screen.queryByTestId("inspector")).toBeNull();

    act(() => (gridProps().onRequestQuote as (strike: number, side: "call" | "put") => void)(55_000, "call"));

    expect(await screen.findByTestId("inspector")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: i18next.t("layout.inspector") })).toHaveAttribute("aria-pressed", "true");
  });

  it("keeps the side panel shown when it already is", async () => {
    boardView({ canRequestPrices: true });
    await screen.findByTestId("chain-grid");

    act(() => (gridProps().onRequestQuote as (strike: number, side: "call" | "put") => void)(55_000, "call"));

    expect(screen.getByRole("button", { name: i18next.t("layout.inspector") })).toHaveAttribute("aria-pressed", "true");
  });

  it("draws the smile of the chain in the trader's theme and hides it on demand", async () => {
    boardView({ theme: "day" });

    expect(await screen.findByTestId("smile-chart")).toBeInTheDocument();
    expect(propsOf("smile-chart").theme).toBe("day");
    expect(propsOf("smile-chart").spotPrice).toBe(60_100);
    expect(propsOf("smile-chart").modelVolatility).toBe(0.55);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("layout.smile") }));

    expect(screen.queryByTestId("smile-chart")).toBeNull();
  });

  it("gives the inspector the chain it values", async () => {
    boardView({ board: boardOf({ VenueNames: ["deribit", "okx"] }) });
    await screen.findByTestId("chain-grid");

    expect(propsOf("inspector")).toMatchObject({
      underlyingSymbol: "BTC",
      spotPrice: 60_100,
      modelVolatility: 0.55,
      venueNames: ["deribit", "okx"],
      signalThresholdInTicks: 2,
    });
    expect(propsOf("inspector").expiryLabel).toBe(describeExpiry("2026-12-25", formatters.expiry));
    expect(propsOf("opportunities")).toMatchObject({ forward: 60_180, thresholdInTicks: 2 });
    expect(propsOf("arbitrages")).toMatchObject({ spotPrice: 60_100, venueNames: ["deribit", "okx"] });
  });

  it("opens the spot index of the underlying and the pricing parameters of the chain", async () => {
    boardView();
    await waitFor(() => expect(screen.getByTitle(i18next.t("markets.openSpotIndex"))).toBeEnabled());

    fireEvent.click(screen.getByTitle(i18next.t("markets.openSpotIndex")));

    expect(await screen.findByRole("region", { name: i18next.t("markets.spotIndex") })).toHaveTextContent(
      `${i18next.t("markets.spotIndex")} · BTC`,
    );

    await waitFor(() => expect(screen.getByTestId("pricing-parameters-trigger")).toBeEnabled());
    fireEvent.click(screen.getByTestId("pricing-parameters-trigger"));

    expect(await screen.findByTestId("pricing-parameters")).toBeInTheDocument();
    expect(propsOf("pricing-parameters")).toMatchObject({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
  });
});
