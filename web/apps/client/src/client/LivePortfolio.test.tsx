import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { describe, expect, it, vi } from "vitest";
import type { Portfolio, PortfolioLine } from "./portfolio";
import { simulatedFrom, simulatedOptionsStorageKey } from "./simulatedOptions";

const streamed = vi.hoisted(() => ({ board: null as unknown, selections: new Set<unknown>() }));

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: (selection: unknown) => {
    streamed.selections.add(selection);
    return { board: streamed.board };
  },
}));

const { LivePortfolio, closingRequestOf, rollingRequestOf } = await import("./LivePortfolio");

function boardOf(): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      Composition: { OptionIds: ["c-50"], IsCall: [true], Strikes: [50_000] },
      values: { BidPrice: [1_000], AskPrice: [1_100], Delta: [0.5], Vega: [40] },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

const portfolio: Portfolio = {
  lines: [
    {
      optionId: "c-50",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 50_000,
      right: "Call",
      netContracts: 2,
      isExpired: false,
    },
  ],
  netPremiumPaid: 1_900,
  trades: 1,
};

const formatters = formattersFor("fr");

function OpenedTicket() {
  const { ticket } = useQuoteTickets();
  return <output data-testid="opened">{ticket ? JSON.stringify(ticket.option.closes) : ""}</output>;
}
const shown = (text: string) => text.replace(/\s/g, " ");

describe("live portfolio of a client", () => {
  it("shows the market value, the profit against the premium paid, delta and vega, and the mark of each position", async () => {
    streamed.board = boardOf();

    render(<LivePortfolio portfolio={portfolio} />);

    const figures = screen.getByText(i18next.t("client.portfolio.value"));
    await waitFor(() => expect(figures.nextElementSibling).toHaveTextContent(shown(formatters.price.format(2_100))));
    const profit = screen.getByText(i18next.t("client.portfolio.profitAndLoss")).nextElementSibling;
    expect(profit).toHaveTextContent(shown(`+${formatters.price.format(200)}`));
    expect(profit).toHaveClass("portfolio-figure--positive");
    const row = within(screen.getByRole("list", { name: i18next.t("client.portfolio.positions") })).getAllByRole(
      "listitem",
    )[0] as HTMLElement;
    expect(row).toHaveTextContent(shown(formatters.price.format(1_050)));
    expect(row).toHaveTextContent(shown(formatters.greek.format(1)));
  });

  it("lays the expiries of the positions on a timeline, with the days left and the value of each", async () => {
    streamed.board = boardOf();

    render(<LivePortfolio portfolio={portfolio} />);

    const timeline = screen.getByRole("list", { name: i18next.t("client.portfolio.timeline") });
    const stops = within(timeline).getAllByRole("listitem");
    expect(stops).toHaveLength(1);
    expect(stops[0]).toHaveTextContent(i18next.t("client.portfolio.timelinePositions", { count: 1 }));
    await waitFor(() => expect(stops[0]).toHaveTextContent(shown(formatters.price.format(2_100))));
  });

  it("tells the next expiry with the days left, and the margin given by the page", async () => {
    streamed.board = boardOf();

    render(<LivePortfolio portfolio={portfolio} margin={<div>margin of the client</div>} />);

    const next = screen.getByText(i18next.t("client.portfolio.nextExpiry")).nextElementSibling;
    expect(next).toHaveTextContent(shown(formatters.expiry.format(new Date("2026-12-25T00:00:00Z"))));
    expect(next?.nextElementSibling).toHaveTextContent(i18next.t("client.market.days", { count: 22 }));
    expect(screen.getByText("margin of the client")).toBeInTheDocument();
  });

  it("follows the chains of the options tried, expired ones left out, and opens the ticket of one", async () => {
    streamed.board = boardOf();
    const tried = (optionId: string, expiryDate: string) => ({
      ...simulatedFrom({ optionId, expiryDate, underlyingSymbol: "BTC", strike: 50_000, right: "Call" }),
    });
    window.localStorage.setItem(
      simulatedOptionsStorageKey,
      JSON.stringify([tried("c-50", "2026-12-25"), tried("old", "2026-11-27")]),
    );
    const onShowChain = vi.fn();
    render(
      <QuoteTicketsProvider>
        <LivePortfolio portfolio={{ lines: [], netPremiumPaid: 0, trades: 0 }} onShowChain={onShowChain} />
      </QuoteTicketsProvider>,
    );

    const options = within(screen.getByRole("list", { name: i18next.t("simulator.options") })).getAllByRole("listitem");
    expect(options).toHaveLength(1);
    await waitFor(() => expect(options[0]).toHaveTextContent(shown(formatters.price.format(1_100))));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("simulator.ask") }));
    expect(onShowChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
    window.localStorage.removeItem(simulatedOptionsStorageKey);
  });

  it("tells no next expiry when every position has expired", () => {
    const expired = portfolio.lines.map((line) => ({ ...line, expiryDate: "2026-11-27", isExpired: true }));

    render(<LivePortfolio portfolio={{ ...portfolio, lines: expired }} />);

    expect(screen.getByText(i18next.t("client.portfolio.nextExpiry")).nextElementSibling).toHaveTextContent("—");
  });

  it("estimates the result of the day from the move of each underlying over 24 hours", async () => {
    streamed.board = boardOf();
    const readSpotHistory = vi.fn(async () => ({
      SampledAtUnixMilliseconds: [],
      Prices: [],
      PriceADayBefore: 59_000,
      Spot: 60_000,
    }));

    render(<LivePortfolio portfolio={portfolio} readSpotHistory={readSpotHistory} />);

    const day = screen.getByText(i18next.t("client.portfolio.day")).nextElementSibling as HTMLElement;
    await waitFor(() => expect(day).toHaveClass("portfolio-figure--positive"));
    expect(day.textContent).toMatch(/^\+/);
    expect(readSpotHistory).toHaveBeenCalledWith("BTC");
  });

  it("shows no result of the day while the move of the underlying is unknown", async () => {
    streamed.board = boardOf();
    const readSpotHistory = vi.fn(async () => {
      throw new Error("hub down");
    });

    render(<LivePortfolio portfolio={portfolio} readSpotHistory={readSpotHistory} />);

    await waitFor(() => expect(readSpotHistory).toHaveBeenCalled());
    expect(screen.getByText(i18next.t("client.portfolio.day")).nextElementSibling).toHaveTextContent("—");
  });

  it("tells the client what its portfolio would make or lose for a spot and volatility move it types", async () => {
    streamed.board = boardOf();
    render(<LivePortfolio portfolio={portfolio} />);
    const whatIf = screen.getByRole("region", { name: i18next.t("client.portfolio.whatIf.title") });
    const spot = within(whatIf).getByLabelText(i18next.t("client.portfolio.whatIf.spotMovePercent"));
    const volatility = within(whatIf).getByLabelText(i18next.t("client.portfolio.whatIf.volatilityMovePoints"));

    fireEvent.change(spot, { target: { value: "10" } });
    fireEvent.change(volatility, { target: { value: "2" } });

    const expected = 2 * 0.5 * 6_000 + 2 * 0.4 * 2;
    await waitFor(() =>
      expect(within(whatIf).getByRole("status")).toHaveTextContent(
        shown(i18next.t("client.portfolio.whatIf.outcome", { amount: `+${formatters.price.format(expected)}` })),
      ),
    );

    const days = within(whatIf).getByLabelText(i18next.t("client.portfolio.whatIf.daysAhead"));
    fireEvent.change(days, { target: { value: "-1" } });
    expect(days).toHaveAttribute("aria-invalid", "true");
    fireEvent.change(days, { target: { value: "0" } });

    fireEvent.change(spot, { target: { value: "80" } });
    expect(within(whatIf).getByRole("status")).toHaveTextContent(i18next.t("client.portfolio.whatIf.outOfBounds"));
    expect(spot).toHaveAttribute("aria-invalid", "true");
  });

  it("says a position waits for its market until its chain arrives", () => {
    streamed.board = null;

    render(<LivePortfolio portfolio={portfolio} />);

    expect(screen.getByText(i18next.t("client.portfolio.waiting"))).toBeInTheDocument();
    expect(screen.getByText(i18next.t("client.portfolio.value")).nextElementSibling).toHaveTextContent("—");
  });

  it("follows each chain with one selection however often the portfolio is rendered again", async () => {
    streamed.board = boardOf();
    streamed.selections.clear();

    const { rerender } = render(<LivePortfolio portfolio={portfolio} />);
    rerender(<LivePortfolio portfolio={{ ...portfolio, lines: portfolio.lines.map((line) => ({ ...line })) }} />);

    await waitFor(() =>
      expect(screen.getByText(i18next.t("client.portfolio.value")).nextElementSibling).toHaveTextContent(
        shown(formatters.price.format(2_100)),
      ),
    );
    expect(streamed.selections.size).toBe(1);
  });

  it("closes a position in one action: the ticket opens on its option at its size, on the side that closes it", async () => {
    streamed.board = boardOf();
    const onShowChain = vi.fn();

    render(
      <QuoteTicketsProvider>
        <LivePortfolio portfolio={portfolio} onShowChain={onShowChain} />
        <OpenedTicket />
      </QuoteTicketsProvider>,
    );
    fireEvent.click(await screen.findByRole("button", { name: i18next.t("client.portfolio.close") }));

    expect(screen.getByTestId("opened")).toHaveTextContent(JSON.stringify({ side: "Sell", contracts: 2 }));
    expect(onShowChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
  });

  it("offers no close for an expired position, a flat one or one whose chain has not arrived", () => {
    const line = portfolio.lines[0] as Portfolio["lines"][number];

    expect(closingRequestOf({ ...line, netContracts: -2 }, boardOf())?.closes).toEqual({ side: "Buy", contracts: 2 });
    expect(closingRequestOf({ ...line, isExpired: true }, boardOf())).toBeNull();
    expect(closingRequestOf({ ...line, netContracts: 0 }, boardOf())).toBeNull();
    expect(closingRequestOf(line, undefined)).toBeNull();
    expect(closingRequestOf({ ...line, strike: 99_000 }, boardOf())).toBeNull();
  });

  it("rolls a long position by buying the calendar and a short one by selling it, for its whole size", () => {
    const line = portfolio.lines[0] as Portfolio["lines"][number];

    const long = rollingRequestOf({ ...line, netContracts: 2 }, boardOf());
    expect(long?.rolls).toEqual({ side: "Buy", contracts: 2 });
    expect(long?.closes).toBeUndefined();
    expect(rollingRequestOf({ ...line, netContracts: -3 }, boardOf())?.rolls).toEqual({ side: "Sell", contracts: 3 });
    expect(rollingRequestOf({ ...line, isExpired: true }, boardOf())).toBeNull();
  });

  it("warns of the chains held that expire within a day, once in a notice and in the portfolio", () => {
    const warn = vi.spyOn(toast, "warning");
    const expiringTomorrow: Portfolio = {
      ...portfolio,
      lines: [
        ...portfolio.lines,
        { ...portfolio.lines[0], optionId: "c-60", expiryDate: "2026-12-04" } as PortfolioLine,
      ],
    };
    const { rerender } = render(<LivePortfolio portfolio={expiringTomorrow} />);
    rerender(<LivePortfolio portfolio={expiringTomorrow} />);

    const warning = i18next.t("client.portfolio.nearExpiry", {
      count: 1,
      chain: chainNameOf("BTC", "2026-12-04", formatters),
      hours: 22,
      time: "08:00",
    });
    const warnings = screen.getByRole("list", { name: i18next.t("client.portfolio.nearExpiryTitle") });
    expect(
      within(warnings)
        .getAllByRole("listitem")
        .map((item) => shown(item.textContent ?? "")),
    ).toEqual([shown(warning)]);
    expect(warn).toHaveBeenCalledOnce();
    warn.mockRestore();
  });

  it("warns of nothing while every position expires later", () => {
    render(<LivePortfolio portfolio={portfolio} />);

    expect(screen.queryByRole("list", { name: i18next.t("client.portfolio.nearExpiryTitle") })).toBeNull();
  });
});
