import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskStressMessage, ValueAtRiskMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { addCockpitViewMessages } from "../apps/cockpit/src/i18n/cockpitViewMessages";
import { DeskPositions } from "../apps/cockpit/src/positions/DeskPositions";

addCockpitViewMessages();

const valueAtRisk: ValueAtRiskMessage = {
  MeasuredAtUnixMilliseconds: 1_800_000_000_000,
  Losses: null,
  CoveredUnderlyings: ["BTC"],
  UnderlyingsWithoutHistory: [],
  EstimatedUnderlyings: [],
  Crises: {
    Underlyings: ["BTC"],
    Lines: ["CrashOfMay2021", "LendersOfJune2022", "ExchangeFailureOfNovember2022"].map((Name) => ({
      Name,
      FirstDay: "2022-11-06",
      LastDay: "2022-11-10",
      ProfitAndLoss: -12_000,
    })),
  },
};

const stress: DeskStressMessage = {
  MeasuredAtUnixMilliseconds: 1_800_000_000_000,
  SpotMovesInPercent: [-30, 0, 30],
  VolatilityMovesInPoints: [0, 25],
  Underlyings: [
    {
      UnderlyingSymbol: "BTC",
      ProfitAndLoss: [-990, 0, -3_980, -1_470, -260, -4_450],
      EstimatedExpiries: [],
      WorstMove: 5,
    },
  ],
  DeskProfitAndLoss: [-990, 0, -3_980, -1_470, -260, -4_450],
  WorstMove: 5,
};

describe("the positions of the desk in a real browser", () => {
  beforeEach(() => {
    vi.stubGlobal("fetch", async () => Response.json([]));
  });
  afterEach(() => vi.unstubAllGlobals());

  it("shows the whole value at risk and stress grid in a window too short for the view, which scrolls as one", async () => {
    const client = {
      describeValueAtRisk: async () => valueAtRisk,
      describeDeskStress: async () => stress,
    } as unknown as QuoteRequestClient;
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <QuoteRequestClientContext.Provider value={client}>
          <div style={{ display: "flex", width: 1200, height: 240 }}>
            <DeskPositions board={null} />
          </div>
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );

    await screen.findByRole("table", { name: /BTC/ });
    await screen.findByRole("status");
    for (const name of ["One-day value at risk", "Stress scenarios"]) {
      const panel = screen.getByRole("region", { name });
      expect(panel.scrollHeight, name).toBeLessThanOrEqual(panel.clientHeight);
      expect(panel.scrollWidth, name).toBeLessThanOrEqual(panel.clientWidth);
    }
    const view = document.querySelector(".desk-positions") as HTMLElement;
    expect(view.scrollHeight).toBeGreaterThan(view.clientHeight);
  });
});
