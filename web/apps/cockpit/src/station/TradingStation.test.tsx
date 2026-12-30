import type { ChainFocus } from "@pricing/desk-kit/chains/chainFocus";
import {
  applyTraderBoardMessage,
  type TraderBoard,
  type TraderBoardMessage,
} from "@pricing/desk-kit/chains/traderBoard";
import { measuresFor, traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import type { DeskPosition } from "../positions/positionMarks";
import { hedgeOf, hedgeOrderOf, routedHedgeOf } from "../quotes/hedgeOrderMessages.testkit";
import { openRequestOrderKey } from "../quotes/openRequestOrder";
import { pricedInVolatility } from "../quotes/quoteUnits.testkit";
import type { PricingSheetView } from "../sheets/PricingSheetView";
import type { SheetRow } from "../sheets/pricingSheet";
import { TradingStation } from "./TradingStation";

vi.mock("@pricing/desk-kit/desk/venueHealth", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  describeVenues: async () => [{ Venue: "deribit", SpotPrice: 50_000, IsSpotFresh: true }],
}));

const sheetProps = vi.hoisted(() => ({ current: null as null | Parameters<typeof PricingSheetView>[0] }));
vi.mock("../sheets/PricingSheetView", () => ({
  PricingSheetView: (props: Parameters<typeof PricingSheetView>[0]) => {
    sheetProps.current = props;
    return <p>the sheet</p>;
  },
}));

const position = (overrides: Partial<DeskPosition> = {}): DeskPosition => ({
  optionId: "call-60000",
  underlyingSymbol: "BTC",
  expiryDate: "2027-12-31",
  strike: 60_000,
  right: "Call",
  netQuantity: -3,
  averageOpenPrice: 3_100,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: "2026-11-27T14:00:00Z",
  ...overrides,
});

const deskOf = (overrides: Partial<DeskQuotingMessage> = {}) =>
  ({ IsHalted: false, Exposure: [], Hedges: null, AwaitedHedges: null, ...overrides }) as DeskQuotingMessage;

const now = Date.now();

function boardOf(symbol = "BTC", overrides: Partial<TraderBoardMessage> = {}): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      UnderlyingSymbol: symbol,
      ExpiryDate: "2026-12-25",
      ValuedAtUnixMilliseconds: now,
      Composition: {
        OptionIds: ["call-60000", "put-60000", "call-70000", "put-70000"],
        IsCall: [true, false, true, false],
        Strikes: [60_000, 60_000, 70_000, 70_000],
      },
      values: {
        TheoreticalValue: [3_000, 2_900, 800, 10_600],
        TickSize: [5, 5, 5, 5],
        Delta: [0.5, -0.5, 0.2, -0.8],
        Vega: [5_000, 5_000, 3_000, 3_000],
        ModelVolatility: [0.5, 0.5, 0.55, 0.55],
        BidPrice: [2_990, 2_890, 790, Number.NaN],
        AskPrice: [3_010, 2_910, 810, Number.NaN],
      },
      ...overrides,
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

type Shown = {
  board?: TraderBoard | null;
  streams?: QuoteStreamMessage[];
  desk?: DeskQuotingMessage;
  positions?: DeskPosition[] | null;
  underlyingSymbol?: string;
};

async function station({
  streams = [],
  desk = deskOf(),
  positions = [],
  underlyingSymbol = "BTC",
  board = null,
}: Shown = {}) {
  vi.stubGlobal("fetch", async (address: string) => {
    if (address.includes("positions")) {
      return positions === null ? new Response(null, { status: 503 }) : Response.json(positions);
    }
    return Response.json([]);
  });
  let push: (views: QuoteStreamMessage[]) => void = () => {};
  const client = {
    watchBlotter: vi.fn((onViews: (views: QuoteStreamMessage[]) => void) => {
      push = onViews;
      return () => {};
    }),
    describeDesk: vi.fn(async () => desk),
    describeAutoPricingRules: vi.fn(async () => ({
      Rules: [],
      ClientTiers: [{ ClientId: "gold-client", Tier: "Gold" }],
    })),
    describeHedgeOrders: vi.fn(async () => [
      hedgeOrderOf({ OrderId: "bitcoin" }),
      hedgeOrderOf({ OrderId: "ether", UnderlyingSymbol: "ETH" }),
    ]),
    hedge: vi.fn(async () => ({ IsExecuted: true, Refusal: null, Hedge: hedgeOf() })),
    pull: vi.fn(async () => Promise.reject(new Error("silo away"))),
    shiftVolatility: vi.fn(async () => {}),
    priceManually: vi.fn(async () => {}),
  };
  const followChain = vi.fn();
  const latestFocus: { current: ChainFocus | null } = { current: null };
  const { unmount } = render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client as unknown as QuoteRequestClient}>
        <TradingStation
          chainOf={(focus) => {
            latestFocus.current = focus;
            return <p>the chain</p>;
          }}
          followChain={followChain}
          board={board}
          underlyingSymbol={underlyingSymbol}
          chime={() => {}}
          readMarkOuts={async () => []}
        />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  const show = (views: QuoteStreamMessage[]) => act(async () => push(views));
  await show(streams);
  const focus = () => latestFocus.current as ChainFocus;
  const choose = (strike: number, side: "call" | "put") =>
    act(async () => focus().onChooseOption({ underlyingSymbol: "BTC", expiryDate: "2026-12-25", strike, side }));
  return { client, show, focus, choose, followChain, unmount };
}

const requests = () => screen.getByRole("region", { name: i18next.t("blotter.title") });
const requestLine = (requestId: string) =>
  requests().querySelector<HTMLElement>(`[data-request-id="${requestId}"]`) as HTMLElement;
const ticket = () => screen.queryByRole("complementary", { name: i18next.t("blotter.detail") });
const book = (underlying = "BTC") => screen.getByRole("region", { name: i18next.t("station.book", { underlying }) });
const openHedges = (underlying = "BTC") =>
  fireEvent.click(within(book(underlying)).getByRole("radio", { name: i18next.t("station.hedges", { underlying }) }));

const calculator = () => screen.queryByRole("region", { name: i18next.t("station.calculator") });
const showPart = (part: "request" | "calculator") =>
  fireEvent.click(screen.getByRole("radio", { name: i18next.t(`station.ticketParts.${part}`) }));
const figureOf = (label: string) =>
  within(calculator() as HTMLElement)
    .getByText(label)
    .nextElementSibling?.textContent?.replaceAll(/\s/g, " ");

describe("what follows the request", () => {
  afterEach(() => vi.unstubAllGlobals());

  const calendar = quoteStream({
    RequestId: "calendar",
    ExpiresAtUnixMilliseconds: now + 90_000,
    Legs: [
      { OptionId: "near", Strike: "60000", Right: "Call", Ratio: 1, Direction: "Sell", ExpiryDate: "2026-12-25" },
      { OptionId: "far", Strike: "65000", Right: "Put", Ratio: 1, Direction: "Buy", ExpiryDate: "2027-01-29" },
    ],
  });

  it("puts the chain, the smile and the positions on the options of the request chosen", async () => {
    const { focus, followChain } = await station({
      streams: [
        quoteStream({ RequestId: "ether", UnderlyingSymbol: "ETH", ExpiresAtUnixMilliseconds: now + 30_000 }),
        calendar,
      ],
      positions: [position({ optionId: "near" }), position({ optionId: "other", strike: 80_000 })],
    });
    expect(followChain).toHaveBeenLastCalledWith({ underlyingSymbol: "ETH", expiryDate: "2026-12-25" });

    fireEvent.click(requestLine("calendar"));

    expect(followChain).toHaveBeenLastCalledWith({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
    expect(focus().options).toEqual([
      { underlyingSymbol: "BTC", expiryDate: "2026-12-25", strike: 60_000, side: "call" },
      { underlyingSymbol: "BTC", expiryDate: "2027-01-29", strike: 65_000, side: "put" },
    ]);
    const table = await within(book()).findByRole("table", { name: i18next.t("positions.openSection") });
    const chosen = table.querySelectorAll('[aria-current="true"]');
    expect(chosen).toHaveLength(1);
    expect(chosen[0]?.textContent).toMatch(/60\s?000/);
  });

  it("leaves the trader on another chain until the request is chosen again", async () => {
    const { followChain, show } = await station({ streams: [calendar] });
    expect(followChain).toHaveBeenCalledTimes(1);

    await show([{ ...calendar, QuoteVersion: 2 }]);
    expect(followChain).toHaveBeenCalledTimes(1);

    fireEvent.click(requestLine("calendar"));
    expect(followChain).toHaveBeenCalledTimes(2);
  });
});

describe("the calculator of the ticket", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("prices the call at the money while no request is open, for any quantity and margin", async () => {
    const { focus, followChain } = await station({ board: boardOf() });

    expect(followChain).not.toHaveBeenCalled();
    expect(focus().options).toEqual([
      { underlyingSymbol: "BTC", expiryDate: "2026-12-25", strike: 60_000, side: "call" },
    ]);
    expect(figureOf(i18next.t("blotter.bid"))).toBe("2 995,00");
    expect(figureOf(i18next.t("blotter.ask"))).toBe("3 005,00");
    expect(figureOf(i18next.t("station.marketPrice"))).toBe("2 990,00 / 3 010,00");

    expect(figureOf(i18next.t("station.volatilityOfThePrice"))).toMatch(/^\d\d,\d % \/ \d\d,\d %$/);

    fireEvent.change(screen.getByLabelText(i18next.t("station.quantity")), { target: { value: "2,5" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.widen") }));

    expect(figureOf(i18next.t("station.clientReceives"))).toBe("7 475,00");
    expect(figureOf(i18next.t("station.clientPays"))).toBe("7 525,00");
    expect(figureOf(i18next.t("station.deltaOfTheQuantity", { underlying: "BTC" }))).toMatch(/^1,25/);
    expect(figureOf(i18next.t("station.vegaOfTheQuantity"))).toBe("125,00");

    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.tighten") }));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.tighten") }));
    expect(figureOf(i18next.t("blotter.bid"))).toBe("2 995,00");
  });

  it("asks for a quantity it can read before giving an amount", async () => {
    await station({ board: boardOf() });
    const quantity = screen.getByLabelText(i18next.t("station.quantity"));

    fireEvent.change(quantity, { target: { value: "two" } });

    expect(quantity).toHaveAttribute("aria-invalid", "true");
    expect(figureOf(i18next.t("station.clientPays"))).toBe("—");
  });

  it("changes option from the chain or from its own fields", async () => {
    const { focus, choose } = await station({ board: boardOf() });

    await choose(70_000, "call");
    expect(figureOf(i18next.t("blotter.ask"))).toBe("805,00");
    expect(screen.getByLabelText(i18next.t("grid.strike"))).toHaveValue("70000");

    fireEvent.click(screen.getByRole("radio", { name: i18next.t("inspector.put") }));
    fireEvent.change(screen.getByLabelText(i18next.t("grid.strike")), { target: { value: "60000" } });
    expect(focus().options).toMatchObject([{ strike: 60_000, side: "put" }]);
    expect(figureOf(i18next.t("blotter.ask"))).toBe("2 905,00");
  });

  it("goes back to the option at the money when the chain shown is another one", async () => {
    const { focus, choose } = await station({ board: boardOf("ETH"), underlyingSymbol: "ETH" });

    await choose(70_000, "put");

    expect(focus().options).toMatchObject([{ underlyingSymbol: "ETH", strike: 60_000, side: "call" }]);
  });

  it("opens beside a request without losing it, and gives way when a request is chosen", async () => {
    const { choose, focus, followChain } = await station({ streams: [quoteStream()], board: boardOf() });
    expect(calculator()).toBeNull();

    await choose(70_000, "call");
    expect(calculator()).toBeInTheDocument();
    expect(ticket()).toBeNull();
    expect(requestLine("request-1")).toHaveAttribute("aria-current", "false");

    showPart("request");
    expect(ticket()).toBeInTheDocument();
    expect(focus().options).toMatchObject([{ strike: 60_000 }]);
    expect(followChain).toHaveBeenCalledTimes(2);

    showPart("calculator");
    expect(calculator()).toBeInTheDocument();
    fireEvent.click(requestLine("request-1"));
    expect(ticket()).toBeInTheDocument();
  });

  it("gives no price on a market that is no longer up to date", async () => {
    await station({ board: boardOf("BTC", { IsSpotStale: true }) });

    expect(screen.getByText(i18next.t("station.marketNotFresh"))).toBeInTheDocument();
    expect(figureOf(i18next.t("blotter.bid"))).toBe("—");
  });

  it("says when the option has no value", async () => {
    await station({ board: boardOf("BTC", { Measures: measuresFor({}, 4) }) });

    expect(screen.getByText(i18next.t("station.noValue"))).toBeInTheDocument();
  });
});

describe("the pricing sheet of the station", () => {
  beforeAll(() => import("../sheets/PricingSheetView"));
  afterEach(() => {
    vi.unstubAllGlobals();
    window.history.replaceState(null, "");
  });

  const leg: SheetRow = {
    id: "leg",
    underlyingSymbol: "BTC",
    expiryDate: "2027-01-29",
    strike: "65000",
    right: "Put",
    quantity: "3",
    side: "Sell",
    volatility: "",
  };
  const packageOfTheSheet = () => screen.queryByRole("region", { name: i18next.t("station.package.title") });

  it("opens under the chain, with a way to the full screen", async () => {
    await station();
    fireEvent.click(within(book()).getByRole("radio", { name: i18next.t("station.sheet", { underlying: "BTC" }) }));

    expect(await within(book()).findByText("the sheet")).toBeInTheDocument();
    expect(within(book()).getByRole("link", { name: i18next.t("station.fullSheet") })).toHaveAttribute(
      "href",
      "/sheets",
    );
  });

  it("receives the option of the calculator with its quantity, once", async () => {
    const { choose } = await station({ board: boardOf() });
    await choose(70_000, "put");
    fireEvent.change(screen.getByLabelText(i18next.t("station.quantity")), { target: { value: "2,5" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("station.addToTheSheet") }));

    expect(await within(book()).findByText("the sheet")).toBeInTheDocument();
    expect(sheetProps.current?.rowsToAdd).toMatchObject([
      {
        underlyingSymbol: "BTC",
        expiryDate: "2026-12-25",
        strike: "70000",
        right: "Put",
        quantity: "2.5",
        side: "Buy",
      },
    ]);
    act(() => sheetProps.current?.onAdded?.());
    expect(sheetProps.current?.rowsToAdd).toEqual([]);
  });

  it("sends its rows to the ticket, shows their options, and gives way to an option or a request chosen", async () => {
    const { focus, choose } = await station({ streams: [quoteStream()], board: boardOf() });
    fireEvent.click(within(book()).getByRole("radio", { name: i18next.t("station.sheet", { underlying: "BTC" }) }));
    await within(book()).findByText("the sheet");
    act(() => sheetProps.current?.onCalculate([leg]));

    expect(packageOfTheSheet()).toBeInTheDocument();
    expect(ticket()).toBeNull();
    expect(focus().options).toEqual([
      { underlyingSymbol: "BTC", expiryDate: "2027-01-29", strike: 65_000, side: "put" },
    ]);
    fireEvent.click(requestLine("request-1"));
    expect(ticket()).toBeInTheDocument();
    expect(packageOfTheSheet()).toBeNull();

    act(() => sheetProps.current?.onCalculate([leg]));
    await choose(70_000, "call");
    expect(packageOfTheSheet()).toBeNull();
    expect(calculator()).toBeInTheDocument();
  });

  it("opens on the package brought from the full screen, until it is closed", async () => {
    window.history.replaceState({ packageRows: [leg] }, "");
    await station({ board: boardOf(), streams: [quoteStream()] });

    expect(packageOfTheSheet()).toBeInTheDocument();
    expect(ticket()).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("station.package.close") }));
    expect(packageOfTheSheet()).toBeNull();
    expect(calculator()).toBeInTheDocument();
  });
});

describe("trading station", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows the chain and says what to do while no request is open", async () => {
    await station();

    expect(screen.getByText("the chain")).toBeInTheDocument();
    expect(within(requests()).getByText(i18next.t("station.noRequest"))).toBeInTheDocument();
    expect(requests()).toHaveTextContent(i18next.t("blotter.openSection", { count: 0 }));
    expect(screen.getByText(i18next.t("station.noTicket"))).toBeInTheDocument();
    expect(ticket()).toBeNull();
    expect(screen.queryByRole("button", { name: i18next.t("station.settledToday", { count: 0 }) })).toBeNull();
  });

  it("lists the requests to answer with their client, size and time left, and opens the most urgent as the ticket", async () => {
    await station({
      streams: [
        quoteStream({ RequestId: "later", ExpiresAtUnixMilliseconds: Date.now() + 90_000 }),
        quoteStream({
          RequestId: "sooner",
          ClientId: "gold-client",
          ClientName: "Ada",
          Quantity: "25",
          Strike: "70000",
          ExpiresAtUnixMilliseconds: Date.now() + 10_000,
        }),
      ],
    });

    const lines = within(requests()).getAllByRole("listitem");
    expect(lines.map((line) => line.querySelector("button")?.dataset.requestId)).toEqual(["sooner", "later"]);
    const sooner = requestLine("sooner");
    expect(sooner).toHaveTextContent("Ada");
    await waitFor(() => expect(sooner).toHaveTextContent("Gold"));
    expect(sooner).toHaveTextContent(i18next.t("station.contracts", { quantity: "25" }));
    expect(sooner).toHaveTextContent(i18next.t("blotter.secondsLeft", { count: 10 }));
    expect(sooner).toHaveClass("station-request--expiring");
    expect(sooner).toHaveAttribute("aria-current", "true");
    expect(requestLine("later")).toHaveAttribute("aria-current", "false");
    expect(ticket()?.textContent).toMatch(/70\s?000/);

    fireEvent.click(requestLine("later"));

    expect(requestLine("later")).toHaveAttribute("aria-current", "true");
    expect(ticket()?.textContent).toMatch(/60\s?000/);
  });

  it("sorts the requests as the trader chose, follows that order from the keyboard and keeps the choice", async () => {
    const streams = [
      quoteStream({ RequestId: "small", ExpiresAtUnixMilliseconds: Date.now() + 30_000 }),
      quoteStream({ RequestId: "large", Quantity: "500", ExpiresAtUnixMilliseconds: Date.now() + 60_000 }),
    ];
    const shown = () =>
      within(requests())
        .getAllByRole("listitem")
        .map((line) => line.querySelector("button")?.dataset.requestId);
    const order = () => screen.queryByRole("combobox", { name: i18next.t("openRequestOrder.label") });
    window.localStorage.removeItem(openRequestOrderKey);
    const { unmount } = await station({ streams });
    expect(shown()).toEqual(["small", "large"]);

    fireEvent.click(requestLine("large"));
    fireEvent.change(order() as HTMLElement, { target: { value: "size" } });
    expect(shown()).toEqual(["large", "small"]);
    fireEvent.keyDown(document, { key: "j" });
    expect(requestLine("small")).toHaveAttribute("aria-current", "true");

    unmount();
    const again = await station({ streams });
    expect(shown()).toEqual(["large", "small"]);
    again.unmount();
    window.localStorage.removeItem(openRequestOrderKey);
    await station({ streams: streams.slice(0, 1) });
    expect(order()).toBeNull();
  });

  it("opens the next request from the keyboard", async () => {
    await station({
      streams: [
        quoteStream({ RequestId: "first", ExpiresAtUnixMilliseconds: Date.now() + 30_000 }),
        quoteStream({ RequestId: "second", ExpiresAtUnixMilliseconds: Date.now() + 60_000 }),
      ],
    });

    fireEvent.keyDown(document, { key: "j" });

    expect(requestLine("second")).toHaveAttribute("aria-current", "true");
  });

  it("leaves the ticket empty once every request is settled, until the trader opens one of them", async () => {
    const { show } = await station({ streams: [quoteStream()] });
    expect(ticket()).toBeInTheDocument();

    const settledNow = { AtUnixMilliseconds: Date.now(), DecidedBy: "desk", Kind: "Expired" as const, Detail: "" };
    await show([quoteStream({ Status: "Expired", Decisions: [settledNow] })]);

    expect(ticket()).toBeNull();
    expect(requestLine("request-1")).toHaveTextContent(i18next.t("quotes.status.Expired"));
    expect(requestLine("request-1")).toHaveAttribute("aria-current", "false");
    fireEvent.click(requestLine("request-1"));
    expect(ticket()).toBeInTheDocument();

    const toggle = screen.getByRole("button", { name: i18next.t("station.settledToday", { count: 1 }) });
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    fireEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(requestLine("request-1")).toBeNull();
  });

  it("tells above the ticket why the desk could not do what was asked", async () => {
    await station({ streams: [quoteStream()] });

    fireEvent.keyDown(document, { key: "x" });

    expect(await screen.findByRole("alert")).toHaveTextContent("silo away");
  });

  it("shows below the chain the open positions of the underlying alone", async () => {
    await station({ positions: [position(), position({ optionId: "ether", underlyingSymbol: "ETH", strike: 4_000 })] });

    const table = await within(book()).findByRole("table", { name: i18next.t("positions.openSection") });
    expect(table.textContent).toMatch(/BTC/);
    expect(table.textContent).not.toMatch(/ETH/);
  });

  it("says when the underlying has no open position, or when they cannot be read", async () => {
    await station({ underlyingSymbol: "ETH", positions: [position()] });
    expect(
      await within(book("ETH")).findByText(i18next.t("station.noPosition", { underlying: "ETH" })),
    ).toBeInTheDocument();
  });

  it("says when the positions cannot be read", async () => {
    await station({ positions: null });

    expect(await within(book()).findByText(i18next.t("positions.unavailable"))).toBeInTheDocument();
  });

  it("shows the hedges of the underlying alone: waiting, working and done", async () => {
    await station({
      desk: deskOf({
        AwaitedHedges: [
          { HedgeId: "waiting", UnderlyingSymbol: "BTC", Side: "Buy", Units: "1" },
          { HedgeId: "other", UnderlyingSymbol: "ETH", Side: "Buy", Units: "7" },
        ],
        Hedges: [routedHedgeOf(), hedgeOf({ HedgeId: "ether", UnderlyingSymbol: "ETH", Fees: "5" })],
      }),
    });

    openHedges();

    expect(await within(book()).findByText(i18next.t("station.nothingToHedge", { underlying: "BTC" }))).toBeVisible();
    const orders = await within(book()).findByRole("list", { name: i18next.t("hedgeOrders.title") });
    expect(orders.querySelectorAll("[data-order-id]")).toHaveLength(1);
    expect(orders.querySelector('[data-order-id="bitcoin"]')).toBeInTheDocument();
    expect(book().querySelectorAll(".hedge-awaited li")).toHaveLength(1);
    expect(book().textContent).not.toMatch(/ETH/);
    expect(book().querySelectorAll(".hedge-table-hedge")).toHaveLength(2);
    expect(within(book()).queryByRole("table", { name: i18next.t("positions.openSection") })).toBeNull();
  });

  it("proposes to hedge the delta the desk holds on the underlying", async () => {
    const { client } = await station({
      desk: deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "90000", VegaPerVolatilityPoint: "0" }] }),
    });

    openHedges();

    fireEvent.click(await within(book()).findByRole("button", { name: i18next.t("riskStrip.sendHedge") }));

    await waitFor(() => expect(client.hedge).toHaveBeenCalledWith("BTC", "Sell", "1.8"));
    await waitFor(() => expect(client.describeDesk.mock.calls.length).toBeGreaterThan(1));
    expect(within(book()).queryByText(i18next.t("station.nothingToHedge", { underlying: "BTC" }))).toBeNull();
  });
});

describe("the station by keyboard", () => {
  const press = (key: string, target: Element = document.body) => act(async () => fireEvent.keyDown(target, { key }));
  const streaming = pricedInVolatility({ RequestId: "first", ExpiryDate: "2026-12-25", TickSize: "5" });
  const newPrice = () => document.querySelector(".ticket-volatility-new");

  it("prepares a tenth of a point with plus, shows the price, and sends it with Enter only", async () => {
    const { client } = await station({ streams: [streaming] });
    await press("Enter");
    await press("+");
    await press("+");
    await press("-");
    expect(newPrice()).not.toBeNull();
    expect(client.shiftVolatility).not.toHaveBeenCalled();

    await press("Enter");
    expect(client.shiftVolatility).toHaveBeenCalledExactlyOnceWith("first", 0.1);
  });

  it("leaves Enter to the button that has the focus", async () => {
    const { client } = await station({ streams: [streaming] });
    await press("+");
    await press("Enter", screen.getByRole("button", { name: new RegExp(i18next.t("blotter.pull")) }));

    expect(client.shiftVolatility).not.toHaveBeenCalled();
  });

  it("types a price after P, leaves the field once it is sent or on Escape, then moves on with J", async () => {
    const { client } = await station({
      streams: [streaming, { ...streaming, RequestId: "second" }],
    });
    const shown = () => requests().querySelector('[aria-current="true"]')?.getAttribute("data-request-id");
    const before = shown();
    await press("p");
    const bid = document.activeElement as HTMLInputElement;
    expect(bid.dataset.blotterKey).toBe("price");
    fireEvent.change(bid, { target: { value: "49,8" } });
    await act(async () => fireEvent.submit(bid.form as HTMLFormElement));
    expect(client.priceManually).toHaveBeenCalledTimes(1);
    expect(document.activeElement).toBe(document.body);

    await press("r");
    await press("Escape", document.activeElement as Element);
    expect(document.activeElement).toBe(document.body);
    await press("j");
    expect(shown()).not.toBe(before);
  });

  it("goes to the hedge of the underlying with H, and sends nothing by itself", async () => {
    const { client } = await station({
      desk: deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "90000", VegaPerVolatilityPoint: "0" }] }),
    });
    await press("h");

    const send = await within(book()).findByRole("button", { name: i18next.t("riskStrip.sendHedge") });
    expect(send).toHaveFocus();
    expect(client.hedge).not.toHaveBeenCalled();
  });

  it("writes the keys beside what they do, out of the names read aloud", async () => {
    await station({ streams: [streaming, { ...streaming, RequestId: "second" }] });
    const hints = [...document.querySelectorAll(".key-hint")];

    expect(hints.map((hint) => hint.textContent)).toEqual(
      expect.arrayContaining(["J K", "P", "− +", "⏎", "← →", "X", "R", "H"]),
    );
    expect(hints.every((hint) => hint.getAttribute("aria-hidden") === "true")).toBe(true);
  });
});
