import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import type { SheetRow, SheetRowValue } from "../sheets/pricingSheet";
import { PackageCalculator } from "./PackageCalculator";

const row = (overrides: Partial<SheetRow> = {}): SheetRow => ({
  id: "r1",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: "60000",
  right: "Call",
  quantity: "1",
  side: "Buy",
  volatility: "",
  ...overrides,
});

const valued = ({ Strike }: Wire.PricingSheetRowMessage): SheetRowValue => ({
  Source: "Listed",
  Refusal: null,
  TheoreticalValue: 3_000,
  DeskFairValue: Strike === 60_000 ? 3_000 : 1_000,
  Delta: 0.5,
  Gamma: 0.0001,
  Vega: 50,
  Theta: -90,
  BidPrice: 2_990,
  AskPrice: 3_010,
  ModelVolatility: 0.55,
  Forward: 60_100,
  DeskVolatility: 0.55,
});

function calculator(valueRows = async (rows: Wire.PricingSheetRowMessage[]) => rows.map(valued)) {
  const onClose = vi.fn();
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <PackageCalculator
        rows={[row(), row({ id: "r2", strike: "70000", side: "Sell", quantity: "2" })]}
        onClose={onClose}
        valueRows={valueRows}
      />
    </QueryClientProvider>,
  );
  return onClose;
}

const price = (label: string) =>
  screen.getByText(i18next.t(label)).nextElementSibling?.textContent?.replaceAll(/\s/g, " ");

describe("calculator of a package of the sheet", () => {
  it("prices the package around its fair, by a margin in volatility points the trader changes", async () => {
    const onClose = calculator();

    await waitFor(() => expect(price("station.deskFair")).toBe("1 000,00"));
    expect(price("station.clientReceives")).toBe("925,00");
    expect(price("station.clientPays")).toBe("1 075,00");
    const legs = screen.getAllByRole("row").slice(1);
    expect(legs.map((leg) => leg.querySelector("td")?.textContent)).toEqual(["+1", "−2"]);
    expect(price("sheets.columns.vega")).toBe("-50,00");

    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.widen") }));
    expect(price("station.clientPays")).toBe("1 090,00");
    for (let click = 0; click < 8; click++) {
      fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.tighten") }));
    }
    expect(price("station.clientReceives")).toBe("1 000,00");
    expect(price("station.clientPays")).toBe("1 000,00");

    fireEvent.click(screen.getByRole("button", { name: i18next.t("station.package.close") }));
    expect(onClose).toHaveBeenCalledOnce();
  });

  it("gives no price while one leg has no value", async () => {
    calculator(async (rows) =>
      rows.map((asked) => (asked.Strike === 60_000 ? valued(asked) : { ...valued(asked), Source: "Unavailable" })),
    );

    expect(await screen.findByText(i18next.t("station.package.notValued", { count: 1 }))).toBeInTheDocument();
    expect(price("station.clientPays")).toBe("—");
    expect(price("sheets.columns.delta")).toBe("—");
  });

  it("gives no price when the engine refuses the package", async () => {
    calculator(async () => Promise.reject(new Error("away")));

    expect(await screen.findByText(i18next.t("station.package.notValued", { count: 2 }))).toBeInTheDocument();
    expect(price("station.deskFair")).toBe("—");
  });
});
