import { DeskClockContext } from "@pricing/desk-kit/shell/deskClock";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { HedgeComparison } from "./HedgeComparison";
import type { ComparedHedge, HedgeComparison as Report } from "./hedgeComparisons";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

const now = Date.UTC(2026, 11, 24, 12);

const hedge: ComparedHedge = {
  strategy: "Twap",
  participationRate: 0,
  followsVolumeProfile: false,
  refusal: null,
  state: "Done",
  filled: 10,
  averagePrice: 100_250.5,
  slippageAgainstArrival: 2.5,
  slippageAgainstTimeWeightedPrice: -1.25,
  slippageAgainstVolumeWeightedPrice: null,
  remaining: [],
};
const report: Report = {
  underlyingSymbol: "ETH",
  marketSamples: 3_600,
  arrivalPrice: 100_000,
  periodTimeWeightedPrice: 100_100,
  periodVolumeWeightedPrice: null,
  periodTradedVolume: 1_500,
  hedges: [
    hedge,
    { ...hedge, strategy: "Vwap" },
    { ...hedge, strategy: "Pov", participationRate: 0.1, state: "Expired", filled: 4, averagePrice: null },
    { ...hedge, strategy: "Pov", participationRate: 0.2, state: null, refusal: "VolumeNotAvailable" },
    { ...hedge, strategy: "Pov", participationRate: 0.3, state: null, refusal: "NotNamedYet" },
  ],
};

function show(answer: Response | Promise<Response>) {
  const ask = vi.fn(async (_path: string, _init: RequestInit) => answer);
  vi.stubGlobal("fetch", ask);
  render(
    <DeskClockContext value={{ now: () => now }}>
      <QueryClientProvider client={new QueryClient()}>
        <HedgeComparison underlyingSymbols={["BTC", "ETH"]} />
      </QueryClientProvider>
    </DeskClockContext>,
  );
  return ask;
}

const type = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const compare = () => fireEvent.click(screen.getByRole("button", { name: "Compare" }));

describe("the comparison of hedges", () => {
  beforeEach(() => {
    vi.mocked(toast.error).mockClear();
    void i18next.changeLanguage("en");
  });
  afterEach(() => {
    vi.unstubAllGlobals();
    void i18next.changeLanguage("fr");
  });

  it("replays the hedge described and lists what each setting paid", async () => {
    const ask = show(new Response(JSON.stringify(report)));
    type("Underlying", "ETH");
    fireEvent.click(screen.getByRole("radio", { name: "Sell" }));
    type("Quantity", "7.5");
    type("Limit price (optional)", "99,000");
    type("Start, in your time", "2026-12-20T08:30");
    type("Duration (minutes)", "90");
    type("1st share of volume (%)", "15");
    type("2nd share of volume (%)", "");
    compare();

    const rows = within(await screen.findByRole("table", { name: "Compared hedges" })).getAllByRole("row");
    expect(
      within(rows[0] as HTMLElement)
        .getAllByRole("columnheader")
        .map((header) => header.textContent),
    ).toEqual(["Setting", "Filled", "Average price", "Against arrival (bp)", "Against TWAP (bp)", "Against VWAP (bp)"]);
    expect(screen.getByText("A positive gap is a cost to the desk.")).toBeInTheDocument();
    expect(rows.slice(1).map((row) => row.textContent)).toEqual([
      "TWAP10100,250.50+2.5-1.3—",
      "VWAP without a volume profile, in equal parts10100,250.50+2.5-1.3—",
      "POV 10%4 deadline reached—+2.5-1.3—",
      "POV 20%no traded volume recorded in the minute before the start",
      "POV 30%NotNamedYet",
    ]);
    expect(screen.getByText("ETH: arrival 100,000.00, TWAP 100,100.00, VWAP —, volume 1.5K")).toBeInTheDocument();
    const [path, init] = ask.mock.calls[0] ?? [];
    expect(path).toBe("/api/backtests/hedge-comparisons");
    expect(JSON.parse(String(init?.body))).toMatchObject({
      underlyingSymbol: "ETH",
      side: "Sell",
      units: 7.5,
      limitPrice: 99_000,
      settings: [{ strategy: "Twap" }, { strategy: "Vwap" }, { strategy: "Pov", participationRate: 0.15 }],
      startsAt: new Date("2026-12-20T08:30").toISOString(),
      endsAt: new Date("2026-12-20T10:00").toISOString(),
    });
  });

  it("says when nothing was recorded over the period", async () => {
    const answer = Promise.withResolvers<Response>();
    show(answer.promise);
    compare();
    expect(await screen.findByRole("status", { name: "Replaying…" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Compare" })).toBeDisabled();
    answer.resolve(new Response(JSON.stringify({ ...report, marketSamples: 0, hedges: [] })));
    expect(await screen.findByText("Period not recorded")).toBeInTheDocument();
    expect(screen.getByText("The history has no quote of this underlying over that period.")).toBeInTheDocument();
  });

  it("proposes the first underlying and keeps one share when the other is cleared", async () => {
    const ask = show(new Response(JSON.stringify(report)));
    type("1st share of volume (%)", "");
    type("2nd share of volume (%)", "25");
    compare();
    await screen.findByRole("table");
    expect(JSON.parse(String(ask.mock.calls[0]?.[1].body))).toMatchObject({
      underlyingSymbol: "BTC",
      side: "Buy",
      settings: [{ strategy: "Twap" }, { strategy: "Vwap" }, { strategy: "Pov", participationRate: 0.25 }],
    });
  });

  it("asks nothing for a hedge that cannot be read", () => {
    const ask = show(new Response(null, { status: 500 }));
    type("Quantity", "many");
    compare();
    expect(toast.error).toHaveBeenCalledWith("Give a positive quantity");
    expect(ask).not.toHaveBeenCalled();
  });

  it("names a history that does not answer", async () => {
    show(new Response(null, { status: 503 }));
    compare();
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("The market history does not answer"));
  });
});
