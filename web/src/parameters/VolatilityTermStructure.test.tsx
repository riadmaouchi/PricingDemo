import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import type { VolatilityTermStructure as Structure } from "./termStructure";
import { VolatilityTermStructure } from "./VolatilityTermStructure";

function structureOf(read: () => Promise<Structure | null>) {
  const readTermStructure = vi.fn(read);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <VolatilityTermStructure underlyingSymbol="BTC" readTermStructure={readTermStructure} />
    </QueryClientProvider>,
  );
  return readTermStructure;
}

const region = () =>
  screen.getByRole("region", { name: i18next.t("parametersView.termStructure.title", { underlying: "BTC" }) });

describe("term structure in the cockpit", () => {
  it("lists each expiry with its at-the-money volatility, risk reversal and butterfly in points, and draws the curve", async () => {
    const formatters = formattersFor("fr");
    const read = structureOf(async () => ({
      ComparedAtUnixMilliseconds: 0,
      Points: [
        { YearsToExpiry: 7 / 365, AtTheMoneyVolatility: 0.55, RiskReversal25Delta: -0.042, Butterfly25Delta: 0.012 },
        { YearsToExpiry: 30 / 365, AtTheMoneyVolatility: 0.5, RiskReversal25Delta: null, Butterfly25Delta: null },
      ],
    }));

    const rows = await waitFor(() => within(region()).getAllByRole("row").slice(1));
    expect(rows.map((row) => Array.from(row.children, (cell) => cell.textContent))).toEqual([
      [
        i18next.t("parametersView.termStructure.days", { count: 7 }),
        formatters.volatility.format(0.55),
        formatters.volatilityPoints.format(-4.2),
        formatters.volatilityPoints.format(1.2),
      ],
      [i18next.t("parametersView.termStructure.days", { count: 30 }), formatters.volatility.format(0.5), "—", "—"],
    ]);
    expect(
      within(region()).getByRole("img", { name: i18next.t("parametersView.termStructure.curve") }),
    ).toBeInTheDocument();
    expect(read).toHaveBeenCalledWith("BTC");
  });

  it("says when no surface exists yet", async () => {
    structureOf(async () => null);

    expect(await within(region()).findByText(i18next.t("parametersView.termStructure.empty"))).toBeInTheDocument();
    expect(within(region()).queryByRole("table")).toBeNull();
  });
});
