import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { deskSessionKey } from "../shell/deskSession";

const hub = vi.hoisted(() => ({ invoke: vi.fn() }));
vi.mock("@pricing/desk-kit/chains/optionChainHub", () => ({
  optionChainConnection: { connected: async () => "connection" },
  invokeOnOptionChainHub: (_connection: unknown, ...call: unknown[]) => hub.invoke(...call),
}));

const { TakingOverPage } = await import("./TakingOverPage");

const hour = 3_600_000;
const now = Date.UTC(2026, 11, 3, 10);
const sessionEnd = now - 16 * hour;
const at = (instant: number) => new Date(instant).toISOString();

const desk = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "4500000", VegaPerVolatilityPoint: "0" }],
  NetVegaPerVolatilityPoint: "0",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "150000",
  Hedges: [{ ExecutedAtUnixMilliseconds: now - hour, Fees: "12.4", Shares: [] }],
  LiftedHalts: [],
  WorstStressLoss: "0",
  MaximumStressLoss: "1000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
};

const position = (index: number, expiryDate = "2027-01-29") => ({
  optionId: `option-${index}`,
  underlyingSymbol: "BTC",
  expiryDate,
  strike: 60_000 + index * 1_000,
  right: "Call",
  netQuantity: -10,
  averageOpenPrice: 1,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: at(now - index * 60_000),
});

type Answers = Record<string, unknown>;

const everything: Answers = {
  "/api/request-history": [{ outcome: "Traded" }, { outcome: "Expired" }],
  "/api/positions/result": [{ underlyingSymbol: "BTC", result: 1_500, optionsMeasured: 3, optionsNotMeasured: 1 }],
  "/api/positions/": [position(0, "2026-12-04"), ...Array.from({ length: 7 }, (_, index) => position(index + 1))],
  "/api/pricing-parameters": [{ underlyingSymbol: "BTC" }, { underlyingSymbol: "ETH" }],
  "/api/market-news/economic-events": {
    events: [{ kind: "Inflation", scheduledAt: at(now + hour), source: "BLS" }],
    unavailableKinds: [],
  },
  "/api/market-news/venue-announcements": {
    announcements: [
      { venue: "Deribit", kind: "Maintenance", title: "Upgrade", link: null, publishedAt: at(now - hour) },
    ],
    unavailableVenues: [],
  },
};

function show(answers: Answers = everything, overrides: object = {}, hedgeResult: string | null = "-2000") {
  const asked = vi.fn(async (path: string) => {
    const known = Object.keys(answers).find((prefix) => path.startsWith(prefix));
    return known ? Response.json(answers[known]) : new Response(null, { status: 502 });
  });
  vi.stubGlobal("fetch", asked);
  const client = {
    describeDesk: async () => ({ ...desk, ...overrides }),
    describeHedgeResult: async () => ({ Result: hedgeResult, UnderlyingsNotMeasured: [], Underlyings: [] }),
  } as unknown as QuoteRequestClient;
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queries}>
      <QuoteRequestClientContext.Provider value={client}>
        <TakingOverPage />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return { asked, refresh: () => act(() => queries.invalidateQueries()) };
}

const text = (key: string, values = {}) => i18next.t(`takingOver.${key}`, values);
const part = (name: string) => screen.findByRole("region", { name: text(`${name}.title`) });
const plain = (element: HTMLElement) => (element.textContent ?? "").replace(/\s/g, " ");
const linesOf = (element: HTMLElement) => within(element).queryAllByRole("listitem").map(plain);

describe("taking over the desk", () => {
  beforeEach(() => {
    hub.invoke.mockImplementation(async (_method: string, underlyingSymbol: string) =>
      underlyingSymbol === "BTC"
        ? [
            {
              UnderlyingSymbol: "BTC",
              ExpiryDate: "2027-01-29",
              AtTheMoneyShift: 1.5,
              SkewShift: -0.25,
              ChangedBy: "alice",
              BackToTheMarketAtUnixMilliseconds: now + 3 * hour,
            },
          ]
        : [],
    );
    window.localStorage.setItem(deskSessionKey, JSON.stringify({ presentAt: now, previousEndedAt: sessionEnd }));
  });
  afterEach(() => {
    window.localStorage.clear();
    vi.unstubAllGlobals();
  });

  it("reads everything since the end of the previous session", async () => {
    const { asked } = show();
    await part("changes");

    expect(screen.getByText(/Depuis votre dernière session/)).toBeInTheDocument();
    const paths = asked.mock.calls.map(([path]) => path);
    expect(paths.some((path) => path.includes(`settledFrom=${encodeURIComponent(at(sessionEnd))}`))).toBe(true);
    expect(paths.some((path) => path.includes(`from=${encodeURIComponent(at(sessionEnd))}`))).toBe(true);
  });

  it("starts at midnight when the browser knows no previous session", async () => {
    window.localStorage.clear();
    show();

    expect(await screen.findByText(/Depuis minuit/)).toBeInTheDocument();
  });

  it("tells what changed, and names six of the positions that moved", async () => {
    show();
    const changes = await part("changes");

    expect(plain(changes)).toContain("2 demandes réglées, dont 1 traitées.");
    expect(plain(changes)).toContain("1 couverture envoyée");
    expect(linesOf(changes)).toHaveLength(6);
    expect(linesOf(changes)[0]).toBe("BTC 04 déc. 26 60 000 C-10");
    expect(within(changes).getByText(text("changes.more", { count: 2 }))).toBeInTheDocument();
    expect(within(changes).queryByRole("alert")).toBeNull();
  });

  it("warns that quoting is halted, and tells the halts that ended", async () => {
    show(everything, {
      IsHalted: true,
      HaltedAtUnixMilliseconds: now - hour,
      LiftedHalts: [
        {
          HaltedAtUnixMilliseconds: now - 3 * hour,
          LiftedAtUnixMilliseconds: now - 2 * hour,
          HaltedBy: "alice",
          LiftedBy: "bob",
          Reason: "feed down",
        },
      ],
    });
    const changes = await part("changes");

    expect(within(changes).getByRole("alert")).toBeInTheDocument();
    expect(within(changes).getByText(/feed down/)).toBeInTheDocument();
  });

  it("adds the hedges to the options, and says how many options have no price", async () => {
    show();
    const result = await part("result");
    const figures = within(result)
      .getAllByRole("definition")
      .map((figure) => [plain(figure), figure.parentElement?.dataset.sign]);

    expect(figures).toEqual([
      ["-500", "negative"],
      ["+1 500", "positive"],
      ["-2 000", "negative"],
    ]);
    expect(within(result).getByText(text("result.notMeasured", { count: 1 }))).toBeInTheDocument();
  });

  it("does not add up a result it knows only a part of", async () => {
    show(everything, {}, null);
    const figures = within(await part("result")).getAllByRole("definition");

    expect(plain(figures[0] as HTMLElement)).toBe(i18next.t("dayReport.unknown"));
    expect(figures[0]?.parentElement).not.toHaveAttribute("data-sign");
  });

  it("shows the limits, the marks about to end, the expiries and the news, each with where to act", async () => {
    show();

    expect(linesOf(await part("limits"))[0]).toMatch(/^Delta BTC90/);
    const [mark] = within(await part("marks")).getAllByRole("listitem");
    expect(plain(mark as HTMLElement)).toBe("BTC 29 janv. 27 : ATM +1,5, skew -0,25 pts (alice)dans 3 h");
    expect(mark).toHaveAttribute("data-level", "close");
    expect(linesOf(await part("expiries"))).toEqual(["04 déc. 26 BTC1 position, 10 contrats"]);
    const news = linesOf(await part("news"));
    expect(news[0]).toContain("Inflation américaine");
    expect(news[1]).toBe("Deribit · Maintenance · Upgrade");
    expect(screen.getAllByRole("link").map((link) => link.getAttribute("href"))).toEqual([
      "/requests",
      "/positions",
      "/positions",
      "/parameters",
      "/station",
      "/news",
    ]);
  });

  it("says when there is nothing to watch", async () => {
    hub.invoke.mockResolvedValue([]);
    show({
      ...everything,
      "/api/positions/": [],
      "/api/market-news/economic-events": { events: [], unavailableKinds: [] },
      "/api/market-news/venue-announcements": { announcements: [], unavailableVenues: [] },
    });

    for (const name of ["marks", "expiries", "news"]) {
      expect(within(await part(name)).getByText(text(`${name}.none`))).toBeInTheDocument();
    }
  });

  it("names the parts that do not answer, and shows the others", async () => {
    show({
      "/api/request-history": [],
      "/api/positions/result": [],
      "/api/positions/": [],
    });

    for (const name of ["marks", "news"]) {
      expect(within(await part(name)).getByRole("status")).toHaveTextContent(text("unavailablePart"));
    }
    expect(linesOf(await part("limits")).length).toBeGreaterThan(0);
  });

  it("follows the desk while it stays open, one part at a time", async () => {
    const answers = { ...everything };
    const quoting: Partial<Record<keyof typeof desk, unknown>> = {};
    const { refresh } = show(answers, quoting);
    await part("changes");

    answers["/api/request-history"] = [{ outcome: "Traded" }];
    await refresh();
    expect(plain(await part("changes"))).toContain("1 demande réglée, 1 traitée.");

    answers["/api/positions/result"] = [
      { underlyingSymbol: "BTC", result: 2_000, optionsMeasured: 4, optionsNotMeasured: 0 },
    ];
    await refresh();
    const result = await part("result");
    expect(within(result).getAllByRole("definition").map(plain)).toEqual(["0", "+2 000", "-2 000"]);
    expect(within(result).queryByText(/sans prix enregistré/)).toBeNull();

    hub.invoke.mockResolvedValue([]);
    await refresh();
    expect(within(await part("marks")).getByText(text("marks.none"))).toBeInTheDocument();

    answers["/api/positions/"] = [];
    await refresh();
    expect(within(await part("expiries")).getByText(text("expiries.none"))).toBeInTheDocument();
    expect(linesOf(await part("changes"))).toEqual([]);

    answers["/api/market-news/economic-events"] = { events: [], unavailableKinds: [] };
    await refresh();
    expect(linesOf(await part("news"))).toEqual(["Deribit · Maintenance · Upgrade"]);

    quoting.IsHalted = true;
    quoting.HaltedAtUnixMilliseconds = now;
    quoting.Hedges = null;
    quoting.NetVegaPerVolatilityPoint = "150000";
    await refresh();
    expect(within(await part("changes")).getByRole("alert")).toBeInTheDocument();
    expect(linesOf(await part("limits"))[0]).toMatch(/^Vega net100/);
  });

  it("changes language with the desk", async () => {
    show();
    await part("changes");

    await act(() => i18next.changeLanguage("en"));

    expect(plain(await part("changes"))).toContain("2 requests settled, 1 of them traded.");
    expect(linesOf(await part("marks"))[0]).toBe("BTC Jan 29, 27: ATM +1.5, skew -0.25 pts (alice)in 3 hr.");
  });

  it("says so when the desk itself does not answer", async () => {
    show({});

    expect(await screen.findByRole("alert")).toHaveTextContent(text("unavailable"));
  });
});
