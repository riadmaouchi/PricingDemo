import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { StressHedgesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { StressHedgesPanel } from "./StressHedgesPanel";

addCockpitViewMessages();

const { amount, strike, expiry } = formattersFor("fr");

const proposed: StressHedgesMessage = {
  UnderlyingSymbol: "BTC",
  MeasuredAtUnixMilliseconds: 1_800_000_000_000,
  WorstLoss: 125_086.4,
  DeltaOnly: { Option: null, OptionContracts: 0, UnderlyingUnits: -0.25, WorstLoss: 118_425, Cost: 0 },
  UnderlyingOnly: { Option: null, OptionContracts: 0, UnderlyingUnits: 0.5, WorstLoss: 113_314, Cost: 0 },
  WithAnOption: [
    {
      Option: { OptionId: "call-1", ExpiryDate: "2027-01-29", Strike: 66_000, Right: "Call" },
      OptionContracts: 8,
      UnderlyingUnits: 1.5,
      WorstLoss: 53_988,
      Cost: 80,
    },
    {
      Option: { OptionId: "put-1", ExpiryDate: "2027-01-29", Strike: 54_000, Right: "Put" },
      OptionContracts: -3,
      UnderlyingUnits: 0,
      WorstLoss: 60_000,
      Cost: 40.4,
    },
  ],
};

function renderHedges(proposeStressHedges: (underlyingSymbol: string) => Promise<StressHedgesMessage | null>) {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <QuoteRequestClientContext.Provider value={{ proposeStressHedges } as unknown as QuoteRequestClient}>
        <StressHedgesPanel underlyingSymbol="BTC" />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return screen.getByRole("button", { name: i18next.t("positions.stress.hedges.propose", { underlying: "BTC" }) });
}

describe("hedges that reduce the worst loss", () => {
  it("asks for the hedges of the underlying only when the trader wants them, and compares them", async () => {
    const propose = vi.fn(async () => proposed);
    const button = renderHedges(propose);
    expect(propose).not.toHaveBeenCalled();
    expect(screen.queryByText(i18next.t("positions.stress.hedges.unavailable"))).toBeNull();

    fireEvent.click(button);

    const table = await screen.findByRole("table", {
      name: i18next.t("positions.stress.hedges.title", { underlying: "BTC" }),
    });
    expect(propose).toHaveBeenCalledExactlyOnceWith("BTC");
    const day = describeExpiry("2027-01-29", expiry);
    const rows = within(table)
      .getAllByRole("row")
      .slice(1)
      .map((row) => [...row.children].map((cell) => cell.textContent));
    expect(rows).toEqual([
      [i18next.t("positions.stress.hedges.none"), "—", "—", amount.format(125_086), amount.format(0)],
      [
        i18next.t("positions.stress.hedges.deltaOnly"),
        "—",
        amount.format(-0.25),
        amount.format(118_425),
        amount.format(0),
      ],
      [
        i18next.t("positions.stress.hedges.underlyingOnly"),
        "—",
        `+${amount.format(0.5)}`,
        amount.format(113_314),
        amount.format(0),
      ],
      [
        i18next.t("positions.stress.hedges.withAnOption"),
        `+${amount.format(8)} call ${strike.format(66_000)} ${day}`,
        `+${amount.format(1.5)}`,
        amount.format(53_988),
        amount.format(80),
      ],
      [
        i18next.t("positions.stress.hedges.withAnOption"),
        `${amount.format(-3)} put ${strike.format(54_000)} ${day}`,
        "—",
        amount.format(60_000),
        amount.format(40),
      ],
    ]);
    expect(screen.getByText(i18next.t("positions.stress.hedges.hint"))).toBeInTheDocument();
  });

  it("says it is looking, and keeps the button from asking twice", async () => {
    const button = renderHedges(() => new Promise(() => {}));

    fireEvent.click(button);

    expect(await screen.findByText(i18next.t("positions.stress.hedges.waiting"))).toBeInTheDocument();
    expect(button).toBeDisabled();
  });

  it.each([
    ["nothing can be hedged", async () => null],
    ["the desk does not answer", async () => Promise.reject(new Error("closed"))],
  ])("says so when %s", async (_, propose) => {
    fireEvent.click(renderHedges(propose));

    expect(await screen.findByText(i18next.t("positions.stress.hedges.unavailable"))).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
  });
});
