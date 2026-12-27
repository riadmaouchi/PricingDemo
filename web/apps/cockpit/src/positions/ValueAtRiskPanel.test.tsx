import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { ValueAtRiskMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { ValueAtRiskPanel } from "./ValueAtRiskPanel";

addCockpitViewMessages();

const formatters = formattersFor("fr");
const dayOf = (day: string) => formatters.expiry.format(new Date(`${day}T00:00:00Z`));
const text = (key: string, values: Record<string, string> = {}) => i18next.t(`positions.valueAtRisk.${key}`, values);

const losses = {
  Days: 999,
  FirstDay: "2024-04-03",
  LastDay: "2026-12-26",
  At95Percent: 12_000.4,
  At99Percent: 25_000,
  ExpectedShortfall: 31_000.6,
  WorstDays: [
    { Day: "2026-12-04", ProfitAndLoss: -40_000.4 },
    { Day: "2026-02-05", ProfitAndLoss: -30_000 },
  ],
};

const measured: ValueAtRiskMessage = {
  MeasuredAtUnixMilliseconds: 1_800_000_000_000,
  Losses: losses,
  CoveredUnderlyings: ["BTC", "ETH"],
  UnderlyingsWithoutHistory: ["SOL", "SPX"],
  EstimatedUnderlyings: ["ETH"],
};

function renderRisk(describeValueAtRisk: () => Promise<ValueAtRiskMessage>) {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queries}>
      <QuoteRequestClientContext.Provider value={{ describeValueAtRisk } as unknown as QuoteRequestClient}>
        <ValueAtRiskPanel />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return queries;
}

describe("value at risk of the desk", () => {
  it("shows the three losses, the days they come from and the worst of them", async () => {
    renderRisk(async () => measured);

    const table = await screen.findByRole("table", { name: text("worstDays") });
    const lossUnder = (name: string) => screen.getByText(text(name)).nextElementSibling?.textContent;
    expect(["ninetyFive", "ninetyNine", "shortfall"].map(lossUnder)).toEqual(
      [12_000, 25_000, 31_001].map((loss) => `${formatters.amount.format(loss)} USD`),
    );
    expect(
      within(table)
        .getAllByRole("rowheader")
        .map((day) => [day.textContent, day.nextElementSibling?.textContent]),
    ).toEqual([
      [dayOf("2026-12-04"), formatters.amount.format(-40_000)],
      [dayOf("2026-02-05"), formatters.amount.format(-30_000)],
    ]);
    expect(
      screen.getByText(
        text("period", {
          underlyings: "BTC, ETH",
          days: formatters.amount.format(999),
          first: dayOf("2024-04-03"),
          last: dayOf("2026-12-26"),
        }),
      ),
    ).toBeInTheDocument();
  });

  it("names what it leaves out and what it only estimates", async () => {
    renderRisk(async () => measured);

    expect(await screen.findByText(text("withoutHistory", { underlyings: "SOL, SPX" }))).toBeInTheDocument();
    expect(screen.getByText(text("estimated", { underlyings: "ETH" }))).toBeInTheDocument();
  });

  it("says nothing of the underlyings when all are measured, nor of the worst days when none loses", async () => {
    renderRisk(async () => ({
      ...measured,
      Losses: { ...losses, WorstDays: [] },
      UnderlyingsWithoutHistory: [],
      EstimatedUnderlyings: [],
    }));

    expect(await screen.findByText(text("ninetyFive"))).toBeInTheDocument();
    expect(screen.queryByText(text("withoutHistory", { underlyings: "" }).trim())).toBeNull();
    expect(screen.queryByText(text("estimated", { underlyings: "" }).trim())).toBeNull();
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("measures nothing for a desk whose underlyings have no history", async () => {
    renderRisk(async () => ({ ...measured, Losses: null, CoveredUnderlyings: [], EstimatedUnderlyings: [] }));

    expect(await screen.findByText(text("notMeasured"))).toBeInTheDocument();
    expect(screen.getByText(text("withoutHistory", { underlyings: "SOL, SPX" }))).toBeInTheDocument();
    expect(screen.queryByText(text("nothingHeld"))).toBeNull();
  });

  it("waits, then says when nothing is held", async () => {
    let answer: (risk: ValueAtRiskMessage) => void = () => {};
    renderRisk(() => new Promise((resolve) => (answer = resolve)));
    expect(screen.getByText(text("waiting"))).toBeInTheDocument();

    answer({
      ...measured,
      Losses: null,
      CoveredUnderlyings: [],
      UnderlyingsWithoutHistory: [],
      EstimatedUnderlyings: [],
    });

    expect(await screen.findByText(text("nothingHeld"))).toBeInTheDocument();
    expect(screen.queryByText(text("waiting"))).toBeNull();
    expect(screen.queryByText(text("notMeasured"))).toBeNull();
  });

  it("follows a book that changes from one measure to the next", async () => {
    const measures = [
      measured,
      measured,
      {
        ...measured,
        Losses: { ...losses, At95Percent: 7, Days: 500, WorstDays: [{ Day: "2026-03-01", ProfitAndLoss: -9 }] },
        CoveredUnderlyings: ["BTC"],
        UnderlyingsWithoutHistory: ["XRP"],
        EstimatedUnderlyings: ["BTC"],
      },
    ];
    const queries = renderRisk(async () => measures.shift() ?? measured);
    await screen.findByText(text("withoutHistory", { underlyings: "SOL, SPX" }));
    const measureAgain = () => act(() => queries.invalidateQueries({ queryKey: ["desk-value-at-risk"] }));

    await measureAgain();
    expect(screen.getByText(text("estimated", { underlyings: "ETH" }))).toBeInTheDocument();
    await measureAgain();

    expect(await screen.findByText(text("withoutHistory", { underlyings: "XRP" }))).toBeInTheDocument();
    expect(screen.getByText(text("estimated", { underlyings: "BTC" }))).toBeInTheDocument();
    expect(screen.getByText("7 USD")).toBeInTheDocument();
    expect(screen.getByRole("rowheader")).toHaveTextContent(dayOf("2026-03-01"));
  });

  it("says when the value at risk cannot be read", async () => {
    renderRisk(async () => {
      throw new Error("the hub is gone");
    });

    expect(await screen.findByText(text("unavailable"))).toBeInTheDocument();
  });
});
