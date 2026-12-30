import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { deskTestInstant } from "../../../../testSetup";
import { OwnPortfolioPage, type OwnRequest, OwnTrades, ownRequestsPath } from "./OwnTrades";

vi.mock("./OwnTokenAccount", () => ({ OwnTokenAccount: () => <p>own token account</p> }));
vi.mock("./MarginFigure", () => ({ MarginFigure: () => <div>margin of the client</div> }));

const formatters = formattersFor("fr");

const traded: OwnRequest = {
  requestId: "r1",
  strategyName: "Call",
  underlyingSymbol: "BTC",
  legs: [
    {
      optionId: "o1",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 62_000,
      right: "Call",
      ratio: 1,
      direction: "Buy",
    },
  ],
  quantity: 10,
  requestedAt: "2026-12-17T09:00:00Z",
  settledAt: "2026-12-17T09:01:00Z",
  outcome: "Traded",
  tradeId: "t1",
  tradeSide: "Buy",
  tradePrice: 3_050,
  rejectionReason: null,
};

const declined: OwnRequest = {
  ...traded,
  requestId: "r2",
  strategyName: "Put spread",
  legs: [
    { ...traded.legs[0], optionId: "o2", right: "Put", strike: 58_000 } as OwnRequest["legs"][number],
    {
      ...traded.legs[0],
      optionId: "o3",
      right: "Put",
      strike: 55_000,
      direction: "Sell",
    } as OwnRequest["legs"][number],
  ],
  outcome: "Rejected",
  tradeId: null,
  tradeSide: null,
  tradePrice: null,
  rejectionReason: "too large",
};

function OpenedTicket() {
  const { ticket } = useQuoteTickets();
  return <output data-testid="opened-ticket">{ticket ? JSON.stringify(ticket.option) : ""}</output>;
}

function view(onTrade?: () => void) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <OwnTrades onTrade={onTrade} />
    </QueryClientProvider>,
  );
}

const region = () => screen.getByRole("region", { name: i18next.t("trades.title") });

describe("own trades of a client", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("offers to trade an option when no position is open yet", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async (_path: string) => new Response(JSON.stringify([declined]), { status: 200 })),
    );
    const onTrade = vi.fn();
    view(onTrade);

    const portfolio = await screen.findByRole("region", { name: i18next.t("trades.portfolio.title") });
    expect(within(portfolio).getByText(i18next.t("trades.portfolio.empty"))).toHaveClass("empty-state-title");
    expect(within(portfolio).getByText(i18next.t("client.activity.portfolioHint"))).toBeInTheDocument();
    fireEvent.click(within(portfolio).getByRole("button", { name: i18next.t("client.activity.tradeAnOption") }));

    expect(onTrade).toHaveBeenCalledOnce();
  });

  it("tells each request as a story: asked, then traded at its price or why the desk did not quote", async () => {
    const fetch = vi.fn(async (_path: string) => new Response(JSON.stringify([traded, declined]), { status: 200 }));
    vi.stubGlobal("fetch", fetch);
    view();

    const timeline = await within(region()).findByRole("list", { name: i18next.t("client.activity.timeline") });
    const [tradedStory, declinedStory] = within(timeline)
      .getAllByRole("listitem")
      .filter((item) => item.parentElement === timeline);
    expect(fetch.mock.calls[0]?.[0]).toBe(ownRequestsPath);
    expect(tradedStory?.querySelector("details")).not.toHaveAttribute("open");
    expect(tradedStory?.querySelector('[data-end="traded"]')).not.toBeNull();
    expect(tradedStory?.textContent).toContain(
      `${chainNameOf("BTC", "2026-12-25", formatters)} ${formatters.strike.format(62_000)} ${i18next.t("trades.rights.Call")} × 10`,
    );
    expect(tradedStory?.textContent).not.toContain("+1 BTC");
    expect(tradedStory?.querySelector(".request-line-detail")?.textContent).toContain(
      `${i18next.t("client.activity.detail.amount")}${formatters.price.format(30_500)}`,
    );
    expect(tradedStory?.textContent).toContain(
      i18next.t("client.activity.story.traded", {
        side: i18next.t("trades.sides.Buy"),
        price: formatters.price.format(3_050),
      }),
    );
    const settled = Date.parse("2026-12-17T09:01:00Z");
    const times = Array.from(tradedStory?.querySelectorAll("time") ?? []);
    expect(times.map((time) => time.getAttribute("datetime"))).toEqual([traded.settledAt, traded.requestedAt]);
    expect(times[0]?.textContent).toBe(relativeTimeOf(settled, deskTestInstant, formatters.relativeTime));
    expect(times[0]?.getAttribute("title")).toContain(formatters.time.format(new Date(settled)));
    expect(declinedStory?.querySelector('[data-end="declined"]')).not.toBeNull();
    expect(declinedStory?.textContent).toContain(i18next.t("client.activity.story.declined", { reason: "too large" }));
    expect(declinedStory?.textContent).toContain("−1 BTC");
  });

  it("asks again for the same option in one click while its expiry still trades, never for a package", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify([traded, declined]), { status: 200 })),
    );
    const onShowChain = vi.fn();
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <QuoteTicketsProvider>
          <OwnTrades onShowChain={onShowChain} />
          <OpenedTicket />
        </QuoteTicketsProvider>
      </QueryClientProvider>,
    );

    const askAgain = await within(region()).findAllByRole("button", { name: i18next.t("client.activity.askAgain") });
    expect(askAgain).toHaveLength(1);
    fireEvent.click(askAgain[0] as HTMLElement);

    expect(onShowChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
    await waitFor(() =>
      expect(JSON.parse(screen.getByTestId("opened-ticket").textContent || "null")).toEqual({
        optionId: "o1",
        underlyingSymbol: "BTC",
        expiryDate: "2026-12-25",
        strike: 62_000,
        right: "Call",
      }),
    );
  });

  it("nets the contracts the client holds above its trades, with the premium it paid", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify([traded, declined]), { status: 200 })),
    );
    view();

    const portfolio = await screen.findByRole("region", { name: i18next.t("trades.portfolio.title") });
    const [line] = within(
      within(portfolio).getByRole("list", { name: i18next.t("client.portfolio.positions") }),
    ).getAllByRole("listitem");
    expect(line?.textContent).toContain("+10");
    expect(line?.textContent).toContain(formatters.relativeTime.format(22, "day"));
    expect(portfolio.textContent).toContain(formatters.price.format(30_500));
  });

  it("filters the requests by outcome and exports what is shown as CSV", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify([traded, declined]), { status: 200 })),
    );
    const created = vi.fn((_blob: Blob) => "blob:my-trades");
    vi.stubGlobal("URL", Object.assign(URL, { createObjectURL: created, revokeObjectURL: vi.fn() }));
    const clicked = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    view();
    const trades = await screen.findByRole("list", { name: i18next.t("client.activity.timeline") });
    const stories = () =>
      within(trades)
        .getAllByRole("listitem")
        .filter((item) => item.parentElement === trades);
    expect(stories()).toHaveLength(2);

    const filters = screen.getByRole("group", { name: i18next.t("trades.filter") });
    fireEvent.click(within(filters).getByRole("button", { name: i18next.t("trades.filters.Rejected") }));
    expect(stories()).toHaveLength(1);
    expect(stories()[0]?.querySelector('[data-end="declined"]')).not.toBeNull();
    expect(within(filters).getByRole("button", { name: i18next.t("trades.filters.Rejected") })).toHaveAttribute(
      "aria-pressed",
      "true",
    );

    fireEvent.click(screen.getByRole("button", { name: i18next.t("trades.exportCsv") }));

    expect(clicked).toHaveBeenCalledOnce();
    const [blob] = created.mock.calls[0] ?? [];
    if (blob === undefined) {
      throw new Error("nothing was exported");
    }
    const exported = await blob.text();
    expect(exported.split("\r\n")).toHaveLength(3);
    expect(exported).toContain("Rejected");
    expect((clicked.mock.instances[0] as unknown as HTMLAnchorElement).download).toMatch(
      /^my-trades-\d{4}-\d{2}-\d{2}\.csv$/,
    );
    clicked.mockRestore();
  });

  it("says when there is nothing yet and when the history is unavailable", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response("[]", { status: 200 })),
    );
    view();
    expect(await within(region()).findByText(i18next.t("trades.empty"))).toHaveClass("empty-state-title");
    expect(within(region()).getByText(i18next.t("client.activity.tradesHint"))).toBeInTheDocument();
  });

  it("alerts when the history cannot be read", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 503 })),
    );
    view();
    await waitFor(() => expect(within(region()).getByRole("alert")).toHaveTextContent(i18next.t("trades.unavailable")));
  });

  it("shows the portfolio as a page of its own, and the activity without it when asked", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify([traded, declined]), { status: 200 })),
    );
    const { unmount } = render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <OwnPortfolioPage />
      </QueryClientProvider>,
    );

    expect(await screen.findByRole("region", { name: i18next.t("trades.portfolio.title") })).toBeInTheDocument();
    expect(screen.queryByRole("list", { name: i18next.t("client.activity.timeline") })).toBeNull();
    expect(screen.getByText("own token account")).toBeInTheDocument();
    expect(screen.getByText("margin of the client")).toBeInTheDocument();
    unmount();

    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <OwnTrades withPortfolio={false} />
      </QueryClientProvider>,
    );
    expect(await screen.findByRole("list", { name: i18next.t("client.activity.timeline") })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: i18next.t("trades.portfolio.title") })).toBeNull();
  });

  it("says the portfolio cannot be read and when it tries again", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 503 })),
    );
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <OwnPortfolioPage />
      </QueryClientProvider>,
    );

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveClass("empty-state--error");
    expect(alert).toHaveTextContent(i18next.t("client.portfolio.unavailableHint"));
  });

  it("reports the trades of the last days against the screen mid where the site shows the screen", async () => {
    const measured = {
      ...traded,
      settledAt: "2026-12-01T09:01:00Z",
      tradeSide: "Buy",
      tradePrice: 3_010,
      screenMidAtTrade: 3_000,
      quantity: 2,
    };
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify([measured]), { status: 200 })),
    );
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <OwnTrades withPortfolio={false} />
      </QueryClientProvider>,
    );

    const report = await screen.findByRole("region", { name: i18next.t("client.activity.execution.title") });
    expect(report).toHaveTextContent(i18next.t("client.activity.execution.window", { count: 7 }));
    const paid = report.querySelector(".execution-quality-paid")?.textContent?.replace(/\s/g, " ");
    expect(paid).toContain(formattersFor("fr").price.format(20).replace(/\s/g, " "));
  });

  it("reports nothing where no trade carries a screen mid", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify([traded, declined]), { status: 200 })),
    );
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <OwnTrades withPortfolio={false} />
      </QueryClientProvider>,
    );

    await screen.findByRole("list", { name: i18next.t("client.activity.timeline") });
    expect(screen.queryByRole("region", { name: i18next.t("client.activity.execution.title") })).toBeNull();
  });
});
