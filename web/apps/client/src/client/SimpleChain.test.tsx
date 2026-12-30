import { buildStrikeRows } from "@pricing/desk-kit/chains/strikeRows";
import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { SimpleChain } from "./SimpleChain";
import { atTheMoneyVolatilityOf } from "./spotHistory";

vi.mock("@pricing/desk-kit/quotes/QuoteTicket", () => ({ QuoteTicket: () => null }));
vi.mock("./ClientParentOrders", () => ({ ClientParentOrders: () => null }));
vi.mock("./ParentOrderTicket", () => ({ ParentOrderTicket: () => null }));
vi.mock("./spotHistory", async (importOriginal) => ({
  ...(await importOriginal<typeof import("./spotHistory")>()),
  describeSpotHistory: async () => ({ SampledAtUnixMilliseconds: [], Prices: [], PriceADayBefore: null, Spot: null }),
}));

const now = Date.UTC(2026, 11, 3, 10, 0, 0);
const strikes = [40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95].map((strike) => strike * 1_000);

function boardOf(overrides: Parameters<typeof traderBoardMessage>[0] = {}): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      SpotPrice: 60_100,
      Forward: 60_200,
      SpotQuotedAtUnixMilliseconds: now - 1_000,
      ValuedAtUnixMilliseconds: now - 1_000,
      Composition: {
        OptionIds: strikes.map((strike) => `c-${strike}`),
        IsCall: strikes.map(() => true),
        Strikes: strikes,
      },
      values: { BidPrice: strikes.map(() => 100), AskPrice: strikes.map(() => 120) },
      ...overrides,
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function TicketProbe() {
  const { ticket } = useQuoteTickets();
  return (
    <output data-testid="ticket">
      {ticket ? `${ticket.option.right} ${ticket.option.strike} ${ticket.option.side}` : ""}
    </output>
  );
}

function view(board: TraderBoard | null, canRequestPrices = true) {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <QuoteTicketsProvider>
        <SimpleChain board={board} now={now} canRequestPrices={canRequestPrices} />
        <TicketProbe />
      </QuoteTicketsProvider>
    </QueryClientProvider>,
  );
}

const strikesShown = () =>
  within(screen.getByRole("table"))
    .getAllByRole("rowheader")
    .map((cell) => cell.textContent);

describe("simple chain of the client", () => {
  beforeAll(async () => {
    await import("./ClientTicket");
    await import("@pricing/desk-kit/chains/ClosedMarket");
  });
  it("shows the ten strikes nearest the forward first, then every strike on demand", () => {
    view(boardOf());

    expect(strikesShown()).toHaveLength(10);
    expect(strikesShown()).not.toContain(formattersFor("fr").strike.format(95_000));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.chain.everyStrike") }));
    expect(strikesShown()).toHaveLength(12);
  });

  it("opens a ticket on the option whose price the client taps", () => {
    view(boardOf());

    fireEvent.click(
      screen.getAllByRole("button", { name: new RegExp(formattersFor("fr").strike.format(60_000)) })[0] as HTMLElement,
    );

    expect(screen.getByTestId("ticket")).toHaveTextContent("Call 60000 Sell");

    fireEvent.click(
      screen.getAllByRole("button", { name: new RegExp(formattersFor("fr").strike.format(60_000)) })[1] as HTMLElement,
    );
    expect(screen.getByTestId("ticket")).toHaveTextContent("Call 60000 Buy");
  });

  it("invites to choose a price until a ticket is open, and only a client who may ask for one", async () => {
    view(boardOf());
    const ticket = await screen.findByRole("complementary", { name: i18next.t("client.ticket.title") });
    expect(ticket).toHaveTextContent(i18next.t("client.ticket.empty"));
    cleanup();

    view(boardOf(), false);
    expect(screen.queryByRole("complementary")).toBeNull();
  });

  it("holds the ticket in a sheet the client may collapse and open again, only once a ticket is open", () => {
    view(boardOf());
    expect(screen.queryByRole("button", { name: i18next.t("client.chain.hideTicket") })).toBeNull();

    fireEvent.click(screen.getAllByRole("button", { name: /Demander un prix|Request a price/ })[0] as HTMLElement);

    const handle = screen.getByRole("button", { name: i18next.t("client.chain.hideTicket") });
    expect(handle).toHaveAttribute("aria-expanded", "true");
    fireEvent.click(handle);
    expect(screen.getByRole("button", { name: i18next.t("client.chain.showTicket") })).toHaveAttribute(
      "aria-expanded",
      "false",
    );
    expect(document.querySelector(".client-ticket")).toHaveAttribute("data-collapsed", "true");
  });

  it("names each price button with the price it shows first, so a voice command saying the price reaches it", () => {
    view(boardOf({}));
    const priceButtons = screen.getAllByRole("button", { name: /Demander un prix|Request a price/ });

    expect(priceButtons.length).toBeGreaterThan(0);
    for (const button of priceButtons) {
      expect(button.getAttribute("aria-label")?.startsWith(button.textContent ?? "")).toBe(true);
    }
  });

  it("tells the client when a closed index opens", async () => {
    await act(async () => view(boardOf({ UnderlyingSymbol: "SPX", IsSpotStale: true })));

    const opening = formattersFor("fr").appointment.format(Date.UTC(2026, 11, 3, 14, 30));
    expect(screen.getByText(i18next.t("board.closed", { opening }))).toHaveClass("panel-hint");
    expect(screen.queryByText(i18next.t("client.chain.unreliable"))).not.toBeInTheDocument();
  });

  it("shows prices without buttons when the client cannot request them or the market is unreliable", () => {
    view(boardOf({ IsSpotStale: true }));

    expect(screen.getAllByRole("status").map((status) => status.textContent)).toContain(
      i18next.t("client.chain.unreliable"),
    );
    expect(screen.queryAllByRole("button", { name: /60/ })).toHaveLength(0);
  });

  it("shows the mid implied volatility of each side next to its prices, a dash when the market implies none", () => {
    const calls = strikes.map(() => true);
    const ids = strikes.map((strike) => `c-${strike}`);
    view(
      boardOf({
        Composition: { OptionIds: [...ids, "p-60000"], IsCall: [...calls, false], Strikes: [...strikes, 60_000] },
        values: {
          BidPrice: [...strikes.map(() => 100), 90],
          AskPrice: [...strikes.map(() => 120), 110],
          MidImpliedVolatility: [...strikes.map((strike) => (strike === 60_000 ? 0.523 : Number.NaN)), 0.547],
        },
      }),
    );

    const atTheMoney = within(screen.getByRole("table"))
      .getAllByRole("row")
      .find((row) => within(row).queryByRole("rowheader")?.textContent === formattersFor("fr").strike.format(60_000));
    const cells = within(atTheMoney as HTMLElement)
      .getAllByRole("cell")
      .map((cell) => cell.textContent);
    expect(cells[0]).toBe(formattersFor("fr").volatility.format(0.523));
    expect(cells.at(-1)).toBe(formattersFor("fr").volatility.format(0.547));
    expect(screen.getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      i18next.t("client.chain.callVolatility"),
      i18next.t("client.chain.callBidPrice"),
      i18next.t("client.chain.callMarkPrice"),
      i18next.t("client.chain.callAskPrice"),
      i18next.t("client.chain.strike"),
      i18next.t("client.chain.putBidPrice"),
      i18next.t("client.chain.putMarkPrice"),
      i18next.t("client.chain.putAskPrice"),
      i18next.t("client.chain.putVolatility"),
    ]);
    const away = within(screen.getByRole("table"))
      .getAllByRole("row")
      .find((row) => within(row).queryByRole("rowheader")?.textContent === formattersFor("fr").strike.format(55_000));
    expect(within(away as HTMLElement).getAllByRole("cell")[0]).toHaveTextContent("—");
  });

  it("shows the delta and theta of each side on demand, a dash where the engine has none", () => {
    view(
      boardOf({
        values: {
          BidPrice: strikes.map(() => 100),
          AskPrice: strikes.map(() => 120),
          Delta: strikes.map((strike) => (strike === 60_000 ? 0.52 : Number.NaN)),
          Theta: strikes.map(() => -12.5),
        },
      }),
    );
    expect(screen.queryByRole("columnheader", { name: i18next.t("client.chain.callDelta") })).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.chain.greeks") }));

    expect(screen.getByRole("button", { name: i18next.t("client.chain.greeks") })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    const atTheMoney = within(screen.getByRole("table"))
      .getAllByRole("row")
      .find((row) => within(row).queryByRole("rowheader")?.textContent === formattersFor("fr").strike.format(60_000));
    const cells = within(atTheMoney as HTMLElement)
      .getAllByRole("cell")
      .map((cell) => cell.textContent);
    expect(cells[0]).toBe(formattersFor("fr").greek.format(-12.5 / 365));
    expect(cells[1]).toBe(formattersFor("fr").greek.format(0.52));
    expect(screen.getAllByRole("columnheader")).toHaveLength(13);
  });

  it("puts the market of the underlying above the chain: spot, at-the-money volatility, forward and days to the expiry", () => {
    const board = boardOf({
      ModelVolatility: 0.53,
      values: {
        BidPrice: strikes.map(() => 100),
        AskPrice: strikes.map(() => 120),
        MidImpliedVolatility: strikes.map((strike) => 0.4 + strike / 1_000_000),
      },
    });
    view(board);

    const market = screen.getByLabelText(i18next.t("client.market.title", { underlying: "BTC" }));
    const shown = market.textContent?.replace(/\s/g, " ") ?? "";
    expect(shown).toContain(formattersFor("fr").price.format(60_100).replace(/\s/g, " "));
    expect(shown).toContain(formattersFor("fr").price.format(60_200).replace(/\s/g, " "));
    const atTheMoney = atTheMoneyVolatilityOf(buildStrikeRows(board), 60_200);
    expect(atTheMoney).not.toBeNull();
    expect(shown).toContain(
      formattersFor("fr")
        .volatility.format(atTheMoney ?? 0)
        .replace(/\s/g, " "),
    );
  });

  it("shows a dash for each figure of the market the chain does not carry, and follows the chain as it moves", () => {
    const marketOf = () =>
      Array.from(
        screen.getByLabelText(i18next.t("client.market.title", { underlying: "BTC" })).querySelectorAll("dd"),
        (figure) => figure.textContent?.replace(/\s/g, " "),
      );
    const queries = new QueryClient();
    const chainAt = (board: TraderBoard, at: number) => (
      <QueryClientProvider client={queries}>
        <QuoteTicketsProvider>
          <SimpleChain board={board} now={at} canRequestPrices />
        </QuoteTicketsProvider>
      </QueryClientProvider>
    );
    const { rerender } = render(
      chainAt(boardOf({ SpotPrice: 0, Forward: Number.NaN, ModelVolatility: 0, ExpiryDate: "soon" }), now),
    );

    expect(marketOf()).toEqual(["—", "—", "—"]);
    expect(screen.getByTestId("hero-spot")).toHaveTextContent("—");

    rerender(chainAt(boardOf({ ModelVolatility: 0.5, ExpiryDate: "2026-12-25" }), now + 86_400_000));

    expect(marketOf().slice(1)).toEqual([
      formattersFor("fr").price.format(60_200).replace(/\s/g, " "),
      i18next.t("client.market.days", { count: 21 }).replace(/\s/g, " "),
    ]);
    expect(screen.getByTestId("hero-spot").textContent?.replace(/\s/g, " ")).toBe(
      formattersFor("fr").price.format(60_100).replace(/\s/g, " "),
    );
  });

  it("shows the indicative prices and volatility of the desk when the client is not licensed for the screen, each one asking for a price", async () => {
    view(
      boardOf({
        values: {
          BidPrice: strikes.map(() => Number.NaN),
          AskPrice: strikes.map(() => Number.NaN),
          TheoreticalValue: strikes.map((strike) => strike / 100),
          ModelVolatility: strikes.map(() => 0.48),
        },
      }),
    );

    expect(screen.getByText(i18next.t("client.chain.indicativeHint"))).toBeInTheDocument();
    expect(screen.getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      i18next.t("client.chain.callModelVolatility"),
      i18next.t("client.chain.callTheoreticalValue"),
      i18next.t("client.chain.strike"),
      i18next.t("client.chain.putTheoreticalValue"),
      i18next.t("client.chain.putModelVolatility"),
    ]);
    const atTheMoney = within(screen.getByRole("table"))
      .getAllByRole("row")
      .find((row) => within(row).queryByRole("rowheader")?.textContent === formattersFor("fr").strike.format(60_000));
    const cells = within(atTheMoney as HTMLElement).getAllByRole("cell");
    expect(cells[0]).toHaveTextContent(formattersFor("fr").volatility.format(0.48).replace(/\s/g, " "), {
      normalizeWhitespace: true,
    });
    expect(within(cells[1] as HTMLElement).getByRole("button")).toHaveTextContent(
      formattersFor("fr").price.format(600).replace(/\s/g, " "),
      { normalizeWhitespace: true },
    );
  });

  it("shows the screen, not the indicative prices, once the client is licensed for it", () => {
    view(boardOf());

    expect(screen.queryByText(i18next.t("client.chain.indicativeHint"))).toBeNull();
    expect(screen.getByRole("columnheader", { name: i18next.t("client.chain.callBidPrice") })).toBeInTheDocument();
  });

  it("shows the mark of each side between its bid and its ask, and keeps only the strikes of the delta band chosen", () => {
    view(
      boardOf({
        values: {
          BidPrice: strikes.map(() => 100),
          AskPrice: strikes.map(() => 120),
          Delta: strikes.map((strike) => Math.max(0, Math.min(1, (90_000 - strike) / 50_000))),
        },
      }),
    );
    const atTheMoney = () =>
      within(screen.getByRole("table"))
        .getAllByRole("row")
        .find((row) => within(row).queryByRole("rowheader")?.textContent === formattersFor("fr").strike.format(60_000));
    expect(within(atTheMoney() as HTMLElement).getAllByRole("cell")[2]).toHaveTextContent(
      formattersFor("fr").price.format(110).replace(/\s/g, " "),
      { normalizeWhitespace: true },
    );
    const shownBefore = within(screen.getByRole("table")).getAllByRole("rowheader").length;

    fireEvent.change(screen.getByLabelText(i18next.t("client.chain.deltaBand")), { target: { value: "core" } });

    const strikesShown = within(screen.getByRole("table"))
      .getAllByRole("rowheader")
      .map((header) => header.textContent);
    expect(strikesShown.length).toBeLessThan(shownBefore);
    expect(strikesShown).toContain(formattersFor("fr").strike.format(60_000));
    expect(strikesShown).not.toContain(formattersFor("fr").strike.format(85_000));
  });

  it("shows one side at a time on demand, marks the forward between its strikes and says once when a strike has no price", () => {
    view(
      boardOf({
        values: {
          BidPrice: strikes.map((strike) => (strike === 55_000 ? Number.NaN : 100)),
          AskPrice: strikes.map((strike) => (strike === 55_000 ? Number.NaN : 120)),
        },
      }),
    );
    const table = () => screen.getByRole("table");

    const spaced = (text: string) => text.replace(/\s/g, " ");
    expect(
      within(table()).getByText(
        spaced(i18next.t("client.chain.moneyLine", { forward: formattersFor("fr").price.format(60_200) })),
        { normalizer: spaced },
      ),
    ).toBeInTheDocument();
    const unpriced = within(table())
      .getAllByRole("row")
      .find((row) => within(row).queryByRole("rowheader")?.textContent === formattersFor("fr").strike.format(55_000));
    expect(
      within(unpriced as HTMLElement)
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual([i18next.t("client.chain.noPriceNow")]);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.chain.sideChoices.call") }));

    expect(within(table()).queryByRole("columnheader", { name: i18next.t("client.chain.putBidPrice") })).toBeNull();
    expect(
      within(table()).getByRole("columnheader", { name: i18next.t("client.chain.callBidPrice") }),
    ).toBeInTheDocument();
  });

  it("waits for the chain", () => {
    view(null);

    expect(screen.getByText(i18next.t("client.chain.waiting"))).toBeInTheDocument();
  });
});
