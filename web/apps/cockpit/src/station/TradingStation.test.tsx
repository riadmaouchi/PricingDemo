import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import type { DeskPosition } from "../positions/positionMarks";
import { hedgeOf, hedgeOrderOf, routedHedgeOf } from "../quotes/hedgeOrderMessages.testkit";
import { TradingStation } from "./TradingStation";

vi.mock("@pricing/desk-kit/desk/venueHealth", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  describeVenues: async () => [{ Venue: "deribit", SpotPrice: 50_000, IsSpotFresh: true }],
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

type Shown = {
  streams?: QuoteStreamMessage[];
  desk?: DeskQuotingMessage;
  positions?: DeskPosition[] | null;
  underlyingSymbol?: string;
};

async function station({ streams = [], desk = deskOf(), positions = [], underlyingSymbol = "BTC" }: Shown = {}) {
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
  };
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client as unknown as QuoteRequestClient}>
        <TradingStation
          chain={<p>the chain</p>}
          board={null}
          underlyingSymbol={underlyingSymbol}
          chime={() => {}}
          readMarkOuts={async () => []}
        />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  const show = (views: QuoteStreamMessage[]) => act(async () => push(views));
  await show(streams);
  return { client, show };
}

const requests = () => screen.getByRole("region", { name: i18next.t("blotter.title") });
const requestLine = (requestId: string) =>
  requests().querySelector<HTMLElement>(`[data-request-id="${requestId}"]`) as HTMLElement;
const ticket = () => screen.queryByRole("complementary", { name: i18next.t("blotter.detail") });
const book = (underlying = "BTC") => screen.getByRole("region", { name: i18next.t("station.book", { underlying }) });
const openHedges = (underlying = "BTC") =>
  fireEvent.click(within(book(underlying)).getByRole("radio", { name: i18next.t("station.hedges", { underlying }) }));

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
