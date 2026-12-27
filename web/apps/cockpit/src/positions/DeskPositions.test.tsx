import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import type { DeskPosition } from "./positionMarks";

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({ useOptionChainStream: () => ({ board: null }) }));

vi.mock("./DeskStressPanel", () => ({ DeskStressPanel: () => null }));
vi.mock("./ValueAtRiskPanel", () => ({ ValueAtRiskPanel: () => null }));

const { DeskPositions } = await import("./DeskPositions");

const formatters = formattersFor("fr");

function position(overrides: Partial<DeskPosition> = {}): DeskPosition {
  return {
    optionId: "call-62000",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: 62_000,
    right: "Call",
    netQuantity: -3,
    averageOpenPrice: 3_100,
    realizedProfitAndLoss: 200,
    tradeCount: 4,
    lastTradedAt: "2026-11-27T14:00:00Z",
    ...overrides,
  };
}

function boardWorth(callValue: number, putValue: number): TraderBoard {
  const message = traderBoardMessage({
    Sequence: 1,
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    values: {
      TheoreticalValue: [callValue, putValue],
      Delta: [0.5, -0.4],
      Gamma: [0.0001, 0.0002],
      Vega: [7_300, 5_000],
      Theta: [-36_500, -18_250],
    },
  });
  message.Composition = { OptionIds: ["call-62000", "put-62000"], IsCall: [true, false], Strikes: [62_000, 62_000] };
  const application = applyTraderBoardMessage(null, message);
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function boardOf(values: Record<string, number[]>, spot = 60_000, valuedAt = 1_000): TraderBoard {
  const message = traderBoardMessage({
    Sequence: 1,
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    SpotPrice: spot,
    ValuedAtUnixMilliseconds: valuedAt,
    values,
  });
  message.Composition = { OptionIds: ["call-62000", "put-62000"], IsCall: [true, false], Strikes: [62_000, 62_000] };
  const application = applyTraderBoardMessage(null, message);
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function deskWith(positions: DeskPosition[] | "unavailable" | "pending", board: TraderBoard | null = null) {
  const fetch = vi.fn(async (_path: string) => {
    if (positions === "pending") {
      return new Promise<Response>(() => {});
    }
    return positions === "unavailable"
      ? new Response(null, { status: 503 })
      : new Response(JSON.stringify(positions), { status: 200 });
  });
  vi.stubGlobal("fetch", fetch);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const view = render(
    <QueryClientProvider client={client}>
      <DeskPositions board={board} />
    </QueryClientProvider>,
  );
  Object.assign(fetch, {
    showBoard: (next: TraderBoard) =>
      view.rerender(
        <QueryClientProvider client={client}>
          <DeskPositions board={next} />
        </QueryClientProvider>,
      ),
  });
  return fetch as typeof fetch & { showBoard: (next: TraderBoard) => void };
}

const cellTexts = (row: HTMLElement) =>
  within(row)
    .getAllByRole("cell")
    .map((cell) => cell.textContent);
const cells = (row: HTMLElement) => within(row).getAllByRole("cell");

describe("desk positions panel", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("reads every desk position from the gateway and says so while it waits", () => {
    const fetch = deskWith("pending");

    expect(fetch.mock.calls[0]?.[0]).toBe("/api/positions/");
    expect(screen.getByRole("region", { name: i18next.t("positions.title") })).toHaveClass("desk-positions");
    expect(screen.getByRole("heading", { level: 2, name: i18next.t("positions.title") })).toHaveClass("panel-title");
    expect(screen.getByRole("status", { name: i18next.t("positions.loading") })).toHaveClass("loading-state");
    expect(screen.queryByText(i18next.t("positions.empty"))).toBeNull();
    expect(document.querySelector(".desk-positions-summary")).toBeNull();
  });

  it("says the positions cannot be read, why and when it tries again, without a table", async () => {
    deskWith("unavailable");

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveClass("empty-state--error");
    expect(alert).toHaveTextContent(i18next.t("positions.unavailable"));
    expect(alert).toHaveTextContent(i18next.t("positions.unavailableHint", { seconds: 3 }));
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.queryByRole("status", { name: i18next.t("positions.loading") })).toBeNull();
  });

  it("shows no summary, greeks nor table when the desk holds nothing", async () => {
    deskWith([]);

    expect(await screen.findByText(i18next.t("positions.emptyTitle"))).toHaveClass("empty-state-title");
    expect(screen.getByText(i18next.t("positions.empty"))).toHaveClass("empty-state-hint");
    expect(document.querySelector(".desk-positions-summary")).toBeNull();
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.queryByTestId("desk-greeks")).toBeNull();
    expect(screen.queryByRole("region", { name: i18next.t("positions.whatIf.title") })).toBeNull();
  });

  it("names the columns of the open positions", async () => {
    deskWith([position()]);

    const table = await screen.findByRole("table", { name: i18next.t("positions.openSection") });
    expect(table).toHaveClass("desk-table", "text-xs");
    expect(
      within(table)
        .getAllByRole("columnheader")
        .map((header) => header.textContent),
    ).toEqual(
      [
        "option",
        "netQuantity",
        "averageOpenPrice",
        "market",
        "deskFair",
        "unrealizedAtMarket",
        "unrealized",
        "realized",
        "trades",
      ].map((column) => i18next.t(`positions.${column}`)),
    );
    expect(screen.queryByRole("heading", { level: 3, name: i18next.t("positions.expiredSection") })).toBeNull();
    expect(screen.queryByRole("table", { name: i18next.t("positions.expiredSection") })).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("colours what the desk is long and what it gains in green, what it is short and what it loses in red", async () => {
    deskWith(
      [
        position({
          netQuantity: 2,
          averageOpenPrice: 2_900,
          realizedProfitAndLoss: -150,
          right: "Put",
          optionId: "put-62000",
        }),
      ],
      boardWorth(3_000, 3_100),
    );

    const row = await screen.findByRole("row", { name: /62\s000 P/ });
    const [, quantity, , , theoretical, , unrealized, realized, trades] = cells(row);
    expect(row).toHaveAttribute("data-state", "open");
    expect(quantity).toHaveClass("pnl-gain");
    expect(theoretical?.textContent).toBe(formatters.price.format(3_100));
    expect(unrealized).toHaveClass("pnl-gain");
    expect(unrealized?.textContent).toBe(formatters.price.format(400));
    expect(realized).toHaveClass("pnl-loss");
    expect(trades).toHaveTextContent("4");
  });

  it("shows a short position losing in red, and nothing coloured for a figure at zero", async () => {
    deskWith(
      [position({ netQuantity: -3, averageOpenPrice: 2_900, realizedProfitAndLoss: 0 })],
      boardWorth(3_000, 2_000),
    );

    const row = await screen.findByRole("row", { name: /62\s000 C/ });
    const [, quantity, , , , , unrealized, realized] = cells(row);
    expect(quantity).toHaveClass("pnl-loss");
    expect(unrealized).toHaveClass("pnl-loss");
    expect(realized).not.toHaveClass("pnl-gain");
    expect(realized).not.toHaveClass("pnl-loss");
  });

  it("leaves the marks empty when the chain on screen does not value the option", async () => {
    deskWith([position({ optionId: "elsewhere" })], boardWorth(3_000, 2_000));

    const row = await screen.findByRole("row", { name: /62\s000 C/ });
    const [, , , market, theoretical, unrealizedAtMarket, unrealized] = cells(row);
    expect(market).toHaveTextContent("—");
    expect(unrealizedAtMarket).toHaveTextContent("—");
    expect(theoretical).toHaveTextContent("—");
    expect(unrealized).toHaveTextContent("—");
    expect(unrealized).not.toHaveClass("pnl-gain");
    expect(unrealized).not.toHaveClass("pnl-loss");
    const group = screen.getByRole("row", { name: /^BTC .* · / });
    expect(cells(group)[1]).toHaveTextContent("—");
    expect(cells(group)[1]).not.toHaveClass("pnl-loss");
    expect(screen.queryByTestId("desk-greeks")).toBeNull();
    expect(screen.queryByRole("region", { name: i18next.t("positions.whatIf.title") })).toBeNull();
  });

  it("adds up the marked positions of a chain on its group row, spanning the columns it does not fill", async () => {
    deskWith(
      [
        position(),
        position({ optionId: "put-62000", right: "Put", netQuantity: 1, averageOpenPrice: 2_500 }),
        position({ optionId: "unmarked", strike: 70_000 }),
      ],
      boardWorth(3_000, 2_000),
    );

    const group = await screen.findByRole("row", { name: /^BTC .* · / });
    expect(group).toHaveClass("positions-group");
    expect(cells(group)[0]).toHaveAttribute("colspan", "6");
    expect(cells(group)[0]).toHaveTextContent(i18next.t("positions.count", { count: 3 }));
    expect(cells(group)[1]?.textContent).toBe(formatters.price.format(300 - 500));
    expect(cells(group)[1]).toHaveClass("pnl-loss");
    expect(cells(group)[2]).toHaveAttribute("colspan", "2");
  });

  it("lists expired positions apart, under their own title, flagged as expired", async () => {
    deskWith([
      position({ optionId: "expired", expiryDate: "2026-11-27" }),
      position({ optionId: "expired-flat", expiryDate: "2026-11-27", netQuantity: 0, strike: 50_000 }),
    ]);

    const table = await screen.findByRole("table", { name: i18next.t("positions.expiredSection") });
    expect(screen.getByRole("heading", { level: 3, name: i18next.t("positions.expiredSection") })).toHaveClass(
      "provider-section-title",
    );
    expect(screen.queryByRole("table", { name: i18next.t("positions.openSection") })).toBeNull();
    const row = within(table).getByRole("row", { name: /62\s000 C/ });
    expect(row).toHaveAttribute("data-state", "expired");
    expect(within(row).getByText(i18next.t("positions.expired"))).toHaveClass("position-expired");
  });

  it("hides flat positions until the trader asks for them, and hides them again", async () => {
    deskWith([position(), position({ optionId: "flat", strike: 70_000, netQuantity: 0, averageOpenPrice: 1_000 })]);

    const toggle = await screen.findByRole("button", { name: i18next.t("positions.flatSection", { count: 1 }) });
    expect(toggle).toHaveClass("positions-flat-toggle");
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("table", { name: i18next.t("positions.flatSectionTitle") })).toBeNull();

    fireEvent.click(toggle);

    expect(toggle).toHaveAttribute("aria-expanded", "true");
    const flat = within(screen.getByRole("table", { name: i18next.t("positions.flatSectionTitle") })).getByRole("row", {
      name: /70\s000 C/,
    });
    expect(flat).toHaveAttribute("data-state", "flat");
    expect(cellTexts(flat)[2]).toBe("—");
    expect(within(flat).queryByText(i18next.t("positions.expired"))).toBeNull();

    fireEvent.click(toggle);

    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("table", { name: i18next.t("positions.flatSectionTitle") })).toBeNull();
  });

  it("never flags a flat position as expired", async () => {
    deskWith([position({ optionId: "expired-flat", expiryDate: "2026-11-27", netQuantity: 0 })]);

    fireEvent.click(await screen.findByRole("button", { name: i18next.t("positions.flatSection", { count: 1 }) }));

    const flat = screen.getByRole("row", { name: /62\s000 C/ });
    expect(flat).toHaveAttribute("data-state", "flat");
    expect(within(flat).queryByText(i18next.t("positions.expired"))).toBeNull();
  });

  it("sums the realized profit and loss of every position in the summary", async () => {
    deskWith([
      position({ realizedProfitAndLoss: 120 }),
      position({ optionId: "expired", expiryDate: "2026-11-27", realizedProfitAndLoss: -20 }),
    ]);

    expect(
      await screen.findByText(
        i18next.t("positions.summary", { open: 1, expired: 1, flat: 0, realized: formatters.price.format(100) }),
      ),
    ).toHaveClass("desk-positions-summary");
  });

  it("names the greeks of the chain on screen with their values", async () => {
    deskWith([position()], boardWorth(3_000, 2_000));

    const greeks = await screen.findByTestId("desk-greeks");
    expect(screen.getByRole("region", { name: i18next.t("positions.whatIf.title") })).toBeInTheDocument();
    expect(greeks).toHaveClass("desk-greeks");
    expect(within(greeks).getByText(i18next.t("positions.greeksOnTheChain", { count: 1 }))).toHaveClass(
      "desk-greeks-caption",
    );
    expect(greeks.querySelectorAll("dl.desk-greek")).toHaveLength(4);
  });

  it("marks a position at the mid of the market and at the desk fair, with its unrealized profit and loss at both", async () => {
    deskWith(
      [position({ netQuantity: 2, averageOpenPrice: 2_900 })],
      boardOf({
        TheoreticalValue: [3_000, 2_000],
        DeskFairValue: [3_050, Number.NaN],
        BidPrice: [2_980, 1_990],
        AskPrice: [3_020, 2_010],
      }),
    );

    const row = await screen.findByRole("row", { name: /62\s000 C/ });
    const [, , , market, deskFair, unrealizedAtMarket, unrealized] = cells(row);
    expect(market?.textContent).toBe(formatters.price.format(3_000));
    expect(deskFair?.textContent).toBe(formatters.price.format(3_050));
    expect(unrealizedAtMarket?.textContent).toBe(formatters.price.format(200));
    expect(unrealizedAtMarket).toHaveClass("pnl-gain");
    expect(unrealized?.textContent).toBe(formatters.price.format(300));
  });

  it("explains the profit and loss of the chain since the board was first seen, and from a new reference on demand", async () => {
    const greeks = {
      Delta: [0.5, -0.4],
      Gamma: [0.0001, 0.0002],
      Vega: [7_000, 5_000],
      Theta: [-36_500, -18_250],
      ModelVolatility: [0.55, 0.55],
    };
    const desk = deskWith(
      [position({ netQuantity: 2 })],
      boardOf(
        { ...greeks, TheoreticalValue: [3_000, 2_000], DeskFairValue: [3_100, 2_000] },
        60_000,
        Date.UTC(2026, 11, 3, 9),
      ),
    );
    expect(await screen.findByRole("row", { name: /62\s000 C/ })).toBeInTheDocument();
    expect(
      (await screen.findByRole("region", { name: i18next.t("positions.explain.title") })).querySelector(
        ".desk-explain-part--total dd",
      )?.textContent,
    ).toBe(formatters.price.format(0));

    desk.showBoard(
      boardOf(
        { ...greeks, TheoreticalValue: [3_050, 2_000], DeskFairValue: [3_170, 2_000] },
        60_100,
        Date.UTC(2026, 11, 3, 10),
      ),
    );

    const explain = await screen.findByRole("region", { name: i18next.t("positions.explain.title") });
    const parts = Object.fromEntries(
      Array.from(explain.querySelectorAll(".desk-explain-part")).map((part) => [
        part.querySelector("dt")?.textContent,
        part.querySelector("dd")?.textContent,
      ]),
    );
    expect(parts[i18next.t("positions.explain.delta")]).toBe(formatters.price.format(2 * 0.5 * 100));
    expect(parts[i18next.t("positions.explain.marks")]).toBe(formatters.price.format(2 * (120 - 100)));
    expect(parts[i18next.t("positions.explain.total")]).toBe(formatters.price.format(2 * 70));
    const deltaBar = explain.querySelector<HTMLElement>(".desk-explain-part--delta .desk-explain-bar");
    expect(explain.querySelector(".desk-explain-part--delta")).toHaveClass("desk-explain-part--gain");
    expect(deltaBar?.style.left).toBe("0%");
    expect(Number.parseFloat(deltaBar?.style.width ?? "0")).toBeGreaterThan(0);
    expect(explain.querySelector(".desk-explain-part--total")).toHaveClass("desk-explain-part--gain");
    expect(explain.querySelector("h3")?.textContent).toContain(
      i18next.t("positions.explain.since", { time: formatters.time.format(Date.UTC(2026, 11, 3, 9)) }),
    );

    fireEvent.click(within(explain).getByRole("button", { name: i18next.t("positions.explain.newReference") }));

    const renewed = screen.getByRole("region", { name: i18next.t("positions.explain.title") });
    expect(renewed.querySelector(".desk-explain-part--total dd")?.textContent).toBe(formatters.price.format(0));
    expect(renewed.querySelector("h3")?.textContent).toContain(
      i18next.t("positions.explain.since", { time: formatters.time.format(Date.UTC(2026, 11, 3, 10)) }),
    );
  });

  it("lays out the expiries the book still holds, the next one marked when it expires within a day", async () => {
    deskWith([
      position({ optionId: "christmas", expiryDate: "2026-12-25", netQuantity: -3 }),
      position({ optionId: "tomorrow", expiryDate: "2026-12-04", netQuantity: 2, underlyingSymbol: "ETH" }),
      position({ optionId: "flat", expiryDate: "2026-12-11", netQuantity: 0 }),
    ]);

    const calendar = await screen.findByRole("region", { name: i18next.t("positions.expiries.title") });
    const expiries = within(calendar).getAllByRole("listitem");
    expect(expiries.map((expiry) => expiry.querySelector(".book-expiry-date")?.textContent)).toEqual([
      formatters.expiry.format(new Date("2026-12-04T00:00:00Z")),
      formatters.expiry.format(new Date("2026-12-25T00:00:00Z")),
    ]);
    expect(expiries[0]).toHaveClass("book-expiry--soon");
    expect(expiries[0]).toHaveTextContent("ETH");
    expect(expiries[1]).not.toHaveClass("book-expiry--soon");
    expect(expiries[1]).toHaveTextContent(
      i18next.t("positions.expiries.holding", { count: 1, contracts: formatters.amount.format(3) }),
    );
  });
});
