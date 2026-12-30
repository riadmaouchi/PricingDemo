import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { PricingSheetView } from "./PricingSheetView";
import { type PricingSheetStore, pricingSheetStorageKey, type SheetRow, type SheetRowValue } from "./pricingSheet";

const formatters = formattersFor("fr");

const listed = (overrides: Partial<SheetRowValue> = {}): SheetRowValue => ({
  Source: "Listed",
  Refusal: null,
  TheoreticalValue: 3_000,
  DeskFairValue: 3_100,
  Delta: 0.5,
  Gamma: 0.0001,
  Vega: 70,
  Theta: -90,
  BidPrice: 2_990,
  AskPrice: 3_010,
  ModelVolatility: 0.55,
  Forward: 60_100,
  DeskVolatility: 0.55,
  ...overrides,
});

const emptyStore = (): PricingSheetStore => ({ read: vi.fn(async () => null), save: vi.fn(async () => {}) });

function sheet(
  valueRows: (rows: Wire.PricingSheetRowMessage[]) => Promise<SheetRowValue[]>,
  store: PricingSheetStore = emptyStore(),
) {
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <PricingSheetView valueRows={valueRows} store={store} saveDelayInMilliseconds={0} />
    </QueryClientProvider>,
  );
}

const region = () => screen.getByRole("region", { name: i18next.t("sheets.title") });
const cell = (column: string, row: number) =>
  within(region()).getByLabelText(i18next.t("sheets.cell", { column: i18next.t(`sheets.columns.${column}`), row }));
const bodyRows = () =>
  within(region())
    .getAllByRole("row")
    .filter((row) => row.className.includes("pricing-sheet-row"));

function type(column: string, row: number, value: string) {
  fireEvent.change(cell(column, row), { target: { value } });
}

describe("pricing sheet view", () => {
  beforeEach(() => window.localStorage.clear());

  it("opens with one empty row ready to type in", () => {
    sheet(vi.fn());

    expect(bodyRows()).toHaveLength(1);
    expect(bodyRows()[0]).toHaveClass("pricing-sheet-row--new");
    expect(within(region()).getByRole("heading", { name: i18next.t("sheets.title") })).toHaveAttribute(
      "title",
      i18next.t("sheets.hint"),
    );
    expect(region().querySelector(".pricing-sheet-header .panel-hint")).toBeNull();
  });

  it("turns the typed last row into a row, opens a new one on the same chain and values the row on the engine", async () => {
    const valueRows = vi.fn(async (rows: Wire.PricingSheetRowMessage[]) => rows.map(() => listed()));
    sheet(valueRows);

    type("underlying", 1, "btc");
    type("expiry", 1, "2026-12-25");
    type("strike", 1, "60000");
    type("quantity", 1, "2");

    expect(bodyRows()).toHaveLength(2);
    expect(cell("underlying", 2)).toHaveValue("BTC");
    expect(cell("expiry", 2)).toHaveValue("2026-12-25");
    await waitFor(() =>
      expect(valueRows).toHaveBeenCalledWith([
        { UnderlyingSymbol: "BTC", ExpiryDate: "2026-12-25", Strike: 60_000, Right: "Call", Volatility: null },
      ]),
    );
    await waitFor(() => expect(bodyRows()[0]?.textContent).toContain(formatters.price.format(3_100)));
    expect(within(bodyRows()[0] as HTMLElement).getByText(i18next.t("sheets.sources.Listed"))).toHaveClass(
      "pricing-sheet-source--listed",
    );
    const totals = region().querySelector(".pricing-sheet-totals");
    expect(totals?.textContent).toContain(i18next.t("sheets.totals", { count: 1 }));
    expect(totals?.textContent).toContain(formatters.price.format(6_200));
  });

  it("names why the engine cannot value a row and leaves it out of the package", async () => {
    sheet(async (rows) =>
      rows.map(() => listed({ Source: "Unavailable", Refusal: "BeyondTheListedExpiries", DeskFairValue: Number.NaN })),
    );

    type("underlying", 1, "BTC");
    type("expiry", 1, "2028-12-29");
    type("strike", 1, "90000");

    const source = await within(bodyRows()[0] as HTMLElement).findByText(i18next.t("sheets.sources.Unavailable"));
    expect(source).toHaveAttribute("title", i18next.t("sheets.refusals.BeyondTheListedExpiries"));
    expect(within(region()).getByText(i18next.t("sheets.totals", { count: 0 }))).toBeInTheDocument();
  });

  it("sells, duplicates and removes rows, and keeps the sheet for the next visit", async () => {
    const valueRows = vi.fn(async (rows: Wire.PricingSheetRowMessage[]) => rows.map(() => listed()));
    const { unmount } = sheet(valueRows);
    type("underlying", 1, "BTC");
    type("expiry", 1, "2026-12-25");
    type("strike", 1, "60000");
    fireEvent.change(cell("side", 1), { target: { value: "Sell" } });
    fireEvent.change(cell("right", 1), { target: { value: "Put" } });

    fireEvent.click(within(bodyRows()[0] as HTMLElement).getByRole("button", { name: i18next.t("sheets.duplicate") }));

    expect(bodyRows()).toHaveLength(3);
    expect(cell("strike", 2)).toHaveValue("60000");
    expect(cell("side", 2)).toHaveValue("Sell");
    expect(cell("right", 2)).toHaveValue("Put");

    fireEvent.click(within(bodyRows()[1] as HTMLElement).getByRole("button", { name: i18next.t("sheets.remove") }));
    expect(bodyRows()).toHaveLength(2);
    expect(within(bodyRows()[1] as HTMLElement).queryByRole("button", { name: i18next.t("sheets.remove") })).toBeNull();

    const saved = JSON.parse(window.localStorage.getItem(pricingSheetStorageKey) ?? "[]") as {
      strike: string;
      side: string;
    }[];
    expect(saved.map((row) => [row.strike, row.side])).toEqual([["60000", "Sell"]]);
    unmount();

    sheet(valueRows);
    expect(cell("strike", 1)).toHaveValue("60000");
    expect(bodyRows()).toHaveLength(2);
  });

  it("opens the sheet the trader saved on the gateway and saves every change there", async () => {
    const saved: SheetRow = {
      id: "s1",
      underlyingSymbol: "ETH",
      expiryDate: "2026-12-25",
      strike: "3000",
      right: "Put",
      quantity: "5",
      side: "Sell",
    };
    const store: PricingSheetStore = { read: vi.fn(async () => [saved]), save: vi.fn(async () => {}) };
    sheet(async (rows) => rows.map(() => listed()), store);

    await waitFor(() => expect(cell("strike", 1)).toHaveValue("3000"));
    expect(bodyRows()).toHaveLength(2);

    type("strike", 1, "3100");

    await waitFor(() => expect(store.save).toHaveBeenLastCalledWith([{ ...saved, strike: "3100" }]));
  });

  it("keeps working from the browser copy when the gateway cannot read the sheet", async () => {
    const store: PricingSheetStore = {
      read: vi.fn(async () => Promise.reject(new Error("offline"))),
      save: vi.fn(async () => {}),
    };
    sheet(vi.fn(), store);

    await waitFor(() => expect(store.read).toHaveBeenCalled());
    expect(bodyRows()).toHaveLength(1);
    const alert = await within(region()).findByRole("alert");
    expect(alert).toHaveTextContent(i18next.t("sheets.unread"));
    expect(alert).toHaveTextContent(i18next.t("sheets.keptHere"));
  });

  it("says a sheet could not be saved, and stops saying it once a save goes through", async () => {
    const save = vi.fn(async () => {});
    save.mockRejectedValueOnce(new Error("offline"));
    sheet(
      vi.fn(async () => []),
      { read: vi.fn(async () => null), save },
    );

    type("underlying", 1, "BTC");
    expect(await within(region()).findByRole("alert")).toHaveTextContent(i18next.t("sheets.unsaved"));

    type("strike", 1, "60000");
    await waitFor(() => expect(within(region()).queryByRole("alert")).toBeNull());
  });

  it("asks the engine nothing while no row is complete", async () => {
    const valueRows = vi.fn(async () => []);
    sheet(valueRows);

    type("underlying", 1, "BTC");
    type("strike", 1, "60000");

    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(valueRows).not.toHaveBeenCalled();
  });
});
