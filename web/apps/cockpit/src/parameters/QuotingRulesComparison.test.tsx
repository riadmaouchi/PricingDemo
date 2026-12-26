import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { QuotingRulesComparison } from "./QuotingRulesComparison";
import type { ComparedQuotingRules, QuotingRulesComparison as Report } from "./quotingRulesComparisons";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

addCockpitViewMessages();

const now = Date.UTC(2026, 11, 24, 12, 34);

const inForce: ComparedQuotingRules = {
  trades: 8,
  hitRatio: 0.8,
  refusedHits: 1,
  partialFills: 2,
  edgeInDollars: 1_250.5,
  markOuts: [
    { horizonInMilliseconds: 1_000, dollars: 1 },
    { horizonInMilliseconds: 60_000, dollars: -320 },
  ],
  peakDollarDelta: 1_500_000,
  peakVegaPerVolatilityPoint: 900,
  riskRefusals: { NetDeltaTooLarge: 1 },
};
const report: Report = {
  underlyingSymbol: "ETH",
  recordedRequests: 25,
  withoutATrade: 12,
  withoutAMarket: 3,
  replayedRequests: 10,
  settings: [inForce, { ...inForce, trades: 0, hitRatio: null, markOuts: [] }],
};

function show(answer: Response | Promise<Response>) {
  const ask = vi.fn(async (_path: string, _init: RequestInit) => answer);
  vi.stubGlobal("fetch", ask);
  const desk = {
    describeAutoPricingRules: vi.fn(async () => ({
      Rules: [],
      IsFromConfiguration: true,
      ChangedBy: null,
      ChangedAtUnixMilliseconds: null,
      ClientTiers: [],
    })),
  } as unknown as QuoteRequestClient;
  render(
    <DeskClockContext value={{ now: () => now }}>
      <QueryClientProvider client={new QueryClient()}>
        <QuoteRequestClientContext value={desk}>
          <QuotingRulesComparison underlyingSymbols={["BTC", "ETH"]} />
        </QuoteRequestClientContext>
      </QueryClientProvider>
    </DeskClockContext>,
  );
  return ask;
}

const type = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const compare = () => fireEvent.click(screen.getByRole("button", { name: "Compare" }));

describe("the comparison of pricing rules", () => {
  beforeEach(() => {
    vi.mocked(toast.error).mockClear();
    void i18next.changeLanguage("en");
  });
  afterEach(() => {
    vi.unstubAllGlobals();
    void i18next.changeLanguage("fr");
  });

  it("replays the period under each half spread and lists what each would have earned", async () => {
    const ask = show(new Response(JSON.stringify(report)));
    type("Underlying", "ETH");
    type("Start, in your time", "2026-12-20T08:00");
    type("Duration (hours)", "3");
    type("Half spread change 1 (ticks)", "");
    type("Half spread change 2 (ticks)", "4");
    type("Half spread change 3 (ticks)", "");
    compare();

    const rows = within(await screen.findByRole("table", { name: "Compared rules" })).getAllByRole("row");
    const cellsOf = (row: HTMLElement | undefined, role: "cell" | "columnheader") =>
      within(row as HTMLElement)
        .getAllByRole(role)
        .map((cell) => cell.textContent);
    expect(cellsOf(rows[0], "columnheader")).toEqual([
      "Half spread",
      "Trades",
      "Hit ratio",
      "Edge ($)",
      "Mark-out at 60 s ($)",
      "Refused (limits)",
      "Partial fills",
      "Peak delta ($)",
    ]);
    expect(cellsOf(rows[1], "cell")).toEqual(["Rules in force", "8", "80%", "1,250.5", "-320", "1", "2", "1.5M"]);
    expect(cellsOf(rows[2], "cell")).toEqual(["+4 tick(s)", "0", "—", "1,250.5", "—", "1", "2", "1.5M"]);
    expect(
      screen.getByText("25 recorded requests, 10 replayed; 12 without a trade, 3 without a recorded market"),
    ).toBeInTheDocument();
    expect(screen.getByText(/a tighter spread does not show the trades it would have won/)).toBeInTheDocument();
    const [path, init] = ask.mock.calls[0] ?? [];
    expect(path).toBe("/api/backtests/quoting-rules-comparisons");
    expect(JSON.parse(String(init?.body))).toMatchObject({
      underlyingSymbol: "ETH",
      from: new Date("2026-12-20T08:00").toISOString(),
      before: new Date("2026-12-20T11:00").toISOString(),
      settings: [{ rules: [{ halfSpreadInTicks: 1 }] }, { rules: [{ halfSpreadInTicks: 5 }] }],
    });
  });

  it("says why nothing could be replayed", async () => {
    const answer = Promise.withResolvers<Response>();
    show(answer.promise);
    compare();
    expect(await screen.findByRole("status", { name: "Replaying…" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Compare" })).toBeDisabled();
    answer.resolve(new Response(JSON.stringify({ ...report, replayedRequests: 0, settings: [] })));
    expect(await screen.findByText("No request to replay")).toBeInTheDocument();
    expect(screen.getByText(/25 recorded requests, 0 replayed/)).toBeInTheDocument();
  });

  it("asks nothing for a change that cannot be quoted", async () => {
    const ask = show(new Response(null, { status: 500 }));
    type("Half spread change 1 (ticks)", "-1");
    compare();
    await waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(
        "A change is a whole number of ticks that leaves every half spread at one tick or more",
      ),
    );
    expect(ask).not.toHaveBeenCalled();
  });

  it.each([
    [400, "Too much market to replay at once: shorten the period"],
    [503, "The history of the requests or of the market does not answer"],
  ])("names a refusal %i", async (status, message) => {
    show(new Response(null, { status }));
    compare();
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith(message));
  });
});
