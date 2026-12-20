import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import { relativeTimeOf } from "../i18n/relativeTime";
import { deskTestInstant } from "../testSetup";
import { type OwnRequest, OwnTrades, ownRequestsPath } from "./OwnTrades";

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

  it("lists the client's settled requests with their outcome, side and price, and the desk's reason on a refusal", async () => {
    const fetch = vi.fn(async (_path: string) => new Response(JSON.stringify([traded, declined]), { status: 200 }));
    vi.stubGlobal("fetch", fetch);
    view();

    const rows = within(await within(region()).findByRole("table", { name: i18next.t("trades.title") })).getAllByRole(
      "row",
    );
    expect(fetch.mock.calls[0]?.[0]).toBe(ownRequestsPath);
    const [, tradedRow, declinedRow] = rows;
    expect(tradedRow).toHaveClass("own-trade--traded");
    expect(tradedRow?.textContent).toContain(i18next.t("trades.outcomes.Traded"));
    expect(tradedRow?.textContent).toContain(i18next.t("trades.sides.Buy"));
    expect(tradedRow?.textContent).toContain(formatters.price.format(3_050));
    expect(tradedRow?.textContent).toContain(`+1 BTC`);
    const settled = Date.parse("2026-12-17T09:01:00Z");
    const settledCell = tradedRow?.querySelector("td");
    expect(settledCell?.textContent).toBe(relativeTimeOf(settled, deskTestInstant, formatters.relativeTime));
    expect(settledCell?.getAttribute("title")).toContain(formatters.time.format(new Date(settled)));
    expect(declinedRow).toHaveClass("own-trade--rejected");
    expect(within(declinedRow as HTMLElement).getByText(i18next.t("trades.outcomes.Rejected"))).toHaveAttribute(
      "title",
      "too large",
    );
    expect(declinedRow?.textContent).toContain("−1 BTC");
    expect(declinedRow?.textContent).toContain("—");
  });

  it("nets the contracts the client holds above its trades, with the premium it paid", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify([traded, declined]), { status: 200 })),
    );
    view();

    const portfolio = await screen.findByRole("region", { name: i18next.t("trades.portfolio.title") });
    const [, line] = within(portfolio).getAllByRole("row");
    expect(line?.textContent).toContain("+10");
    expect(line?.textContent).toContain(i18next.t("trades.portfolio.live"));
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
    const trades = await screen.findByRole("table", { name: i18next.t("trades.title") });
    expect(within(trades).getAllByRole("row")).toHaveLength(3);

    const filters = screen.getByRole("group", { name: i18next.t("trades.filter") });
    fireEvent.click(within(filters).getByRole("button", { name: i18next.t("trades.filters.Rejected") }));
    expect(within(trades).getAllByRole("row")).toHaveLength(2);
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
});
