import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { QuotingRulesStudies } from "./QuotingRulesStudies";
import type { ComparedQuotingRule, ComparedQuotingRules } from "./quotingRulesComparisons";
import type { QuotingRulesStudy, StudiedDay } from "./studiedQuotingRules";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

addCockpitViewMessages();

const now = Date.UTC(2026, 11, 25, 12);

const earning = (edgeInDollars: number): ComparedQuotingRules => ({
  trades: 4,
  hitRatio: 0.5,
  refusedHits: 0,
  partialFills: 0,
  edgeInDollars,
  markOuts: [],
  peakDollarDelta: 1_000,
  peakVegaPerVolatilityPoint: 0,
  riskRefusals: {},
});

const rulesAt = (halfSpreadInTicks: number) => [{ halfSpreadInTicks } as ComparedQuotingRule];

const dayWith = (day: string, changed: Partial<StudiedDay>): StudiedDay => ({
  day,
  recordedRequests: 10,
  withoutATrade: 2,
  withoutAMarket: 1,
  partsTooBusyToReplay: 0,
  isUnanswered: false,
  settings: [earning(100), earning(140)],
  ...changed,
});

const finished: QuotingRulesStudy = {
  id: "study",
  underlyingSymbol: "BTC",
  askedAt: "2026-12-25T09:00:00Z",
  firstDay: "2026-12-21",
  lastDay: "2026-12-23",
  isFinished: true,
  days: [
    dayWith("2026-12-21", {}),
    dayWith("2026-12-22", { partsTooBusyToReplay: 2 }),
    dayWith("2026-12-23", { recordedRequests: 0, isUnanswered: true, settings: [] }),
  ],
  settings: [
    { rules: rulesAt(1), total: earning(200) },
    { rules: rulesAt(3), total: earning(280) },
  ],
};
const underWay = { ...finished, isFinished: false, days: [] };

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

function show(kept: () => Response, asked: () => Response = () => json(underWay, 202)) {
  const ask = vi.fn(async (_path: string, init: RequestInit) => (init.method === "POST" ? asked() : kept()));
  vi.stubGlobal("fetch", ask);
  const desk = {
    describeAutoPricingRules: vi.fn(async () => ({ Rules: [], ClientTiers: [] })),
  } as unknown as QuoteRequestClient;
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <DeskClockContext value={{ now: () => now }}>
      <QueryClientProvider client={queryClient}>
        <QuoteRequestClientContext value={desk}>
          <QuotingRulesStudies underlyingSymbols={["BTC", "ETH"]} />
        </QuoteRequestClientContext>
      </QueryClientProvider>
    </DeskClockContext>,
  );
  return ask;
}

const type = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const study = () => fireEvent.click(screen.getByRole("button", { name: "Study" }));
const rowsOf = (table: HTMLElement) =>
  within(table)
    .getAllByRole("row")
    .map((row) => Array.from(row.children, (cell) => cell.textContent));

describe("the study of pricing rules over several days", () => {
  beforeEach(() => {
    vi.mocked(toast.error).mockClear();
    void i18next.changeLanguage("en");
  });
  afterEach(() => {
    vi.unstubAllGlobals();
    void i18next.changeLanguage("fr");
  });

  it("shows the latest study: its total, then the edge of each day, and what could not be replayed", async () => {
    show(() => json([finished, { ...finished, id: "older", underlyingSymbol: "ETH" }]));

    expect(await screen.findByText("BTC from 2026-12-21 to 2026-12-23: 3 of 3 day(s)")).toBeInTheDocument();
    const total = rowsOf(screen.getByRole("table", { name: "Total of the study" }));
    expect(total.slice(1).map((cells) => [cells[0], cells[3]])).toEqual([
      ["Rules in force", "200"],
      ["+2 tick(s)", "280"],
    ]);
    expect(rowsOf(screen.getByRole("table", { name: "Edge of each day ($)" }))).toEqual([
      ["Day", "Replayed", "Rules in force", "+2 tick(s)"],
      ["2026-12-21", "7", "100", "140"],
      ["2026-12-22 · 2 part(s) too busy to replay", "7", "100", "140"],
      ["2026-12-23 · no answer from the history", "—"],
    ]);
    expect(screen.getByText(/The replayed desk starts flat each day/)).toBeInTheDocument();
    expect(screen.queryByRole("status", { name: "Study under way…" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Study" })).toBeEnabled();
  });

  it("asks for the days and changes typed, then waits for the study before another one", async () => {
    let kept: QuotingRulesStudy[] = [];
    const ask = show(
      () => json(kept),
      () => {
        kept = [underWay];
        return json(underWay, 202);
      },
    );
    type("Underlying", "ETH");
    type("First day", "2026-12-21");
    type("Last day", "2026-12-23");
    type("Half spread change 1 (ticks)", "2");
    type("Half spread change 2 (ticks)", "");
    type("Half spread change 3 (ticks)", "");
    study();

    expect(await screen.findByRole("status", { name: "Study under way…" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Study" })).toBeDisabled();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    const [path, init] = ask.mock.calls.find(([, sent]) => sent.method === "POST") ?? [];
    expect(path).toBe("/api/backtests/quoting-rules-studies");
    expect(JSON.parse(String(init?.body))).toMatchObject({
      underlyingSymbol: "ETH",
      firstDay: "2026-12-21",
      lastDay: "2026-12-23",
      settings: [{ rules: [{ halfSpreadInTicks: 1 }] }, { rules: [{ halfSpreadInTicks: 3 }] }],
    });
  });

  it("asks nothing for a day that is not over", async () => {
    const ask = show(() => json([]));
    type("Last day", "2026-12-25");
    study();
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("The last day must be over (UTC)"));
    expect(ask.mock.calls.every(([, init]) => init.method !== "POST")).toBe(true);
  });

  it("says when the previous study is not finished", async () => {
    show(
      () => json([]),
      () => json({}, 409),
    );
    study();
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("Your previous study is not finished"));
  });

  it("offers no form when studies are not available", async () => {
    show(() => json({}, 503));
    expect(await screen.findByText("Studies are not available")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Study" })).not.toBeInTheDocument();
  });
});
