import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { PricingSheetView } from "./PricingSheetView";
import { type PricingSheet, pricingSheetStorageKey, type SheetRow, type SheetRowValue } from "./pricingSheet";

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

const row = (overrides: Partial<SheetRow> = {}): SheetRow => ({
  id: "s1",
  underlyingSymbol: "ETH",
  expiryDate: "2026-12-25",
  strike: "3000",
  right: "Put",
  quantity: "5",
  side: "Sell",
  volatility: "",
  ...overrides,
});

const storeOf = (sheets: PricingSheet[] | null) => ({
  read: vi.fn(async () => sheets),
  save: vi.fn(async (_sheets: PricingSheet[]) => {}),
});

type Asked = Wire.PricingSheetRowMessage[];

function sheet({
  valueRows = async (rows: Asked) => rows.map(() => listed()),
  store = storeOf(null),
  ...props
}: Partial<Parameters<typeof PricingSheetView>[0]> = {}) {
  const onCalculate = vi.fn();
  const view = render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <PricingSheetView
        valueRows={valueRows}
        store={store}
        saveDelayInMilliseconds={0}
        onCalculate={onCalculate}
        {...props}
      />
    </QueryClientProvider>,
  );
  return { ...view, onCalculate };
}

const cell = (column: string, line: number) =>
  screen.getByLabelText(i18next.t("sheets.cell", { column: i18next.t(`sheets.columns.${column}`), row: line }));
const strikes = () =>
  screen
    .getAllByLabelText(new RegExp(`^${i18next.t("sheets.columns.strike")}, `))
    .map((input) => (input as HTMLInputElement).value);
const button = (name: string, options = {}) =>
  screen.getByRole("button", { name: i18next.t(`sheets.${name}`, options) });
const totals = () => document.querySelector(".pricing-sheet-totals")?.textContent?.replace(/\s/g, " ");

function click(element: HTMLElement) {
  fireEvent.click(element);
}

class ShownAtOnce {
  constructor(private readonly tell: ResizeObserverCallback) {}
  observe(target: Element) {
    const contentRect = { width: 1_600, height: 400 } as DOMRectReadOnly;
    this.tell([{ target, contentRect } as ResizeObserverEntry], this);
  }
  unobserve() {}
  disconnect() {}
}

describe("pricing sheet view", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.stubGlobal("ResizeObserver", ShownAtOnce);
    vi.spyOn(Element.prototype, "clientHeight", "get").mockReturnValue(400);
    vi.spyOn(Element.prototype, "clientWidth", "get").mockReturnValue(1_600);
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it("opens with one empty row ready to type in and nothing to send nor to undo", async () => {
    const valueRows = vi.fn(async () => []);
    sheet({ valueRows });

    await waitFor(() => expect(strikes()).toEqual([""]));
    for (const name of ["calculatePackage", "undo", "redo", "removeSheet"]) {
      expect(button(name)).toBeDisabled();
    }
    expect(screen.queryByRole("button", { name: i18next.t("sheets.removeRow", { row: 1 }) })).toBeNull();
    expect(valueRows).not.toHaveBeenCalled();
  });

  it("values each row on the engine, at the volatility typed or at that of the desk, and adds up the package", async () => {
    const valueRows = vi.fn(async (rows: Asked) => rows.map(() => listed()));
    sheet({
      valueRows,
      store: storeOf([
        { name: "desk", rows: [row({ side: "Buy" }), row({ id: "s2", quantity: "1", volatility: "61.5" })] },
      ]),
    });

    await waitFor(() => expect(cell("deskFair", 2)).toHaveTextContent(/3.100,00/));
    const asked = { UnderlyingSymbol: "ETH", ExpiryDate: "2026-12-25", Strike: 3_000, Right: "Put" };
    expect(valueRows).toHaveBeenLastCalledWith([
      { ...asked, Volatility: null },
      { ...asked, Volatility: 0.615 },
    ]);
    expect(cell("volatility", 2)).toHaveValue("61,5");
    expect(cell("volatility", 1).closest(".sheet-cell")?.textContent).toBe(formatters.volatility.format(0.55));
    expect(totals()).toContain(i18next.t("sheets.totals", { count: 2 }));
    expect(totals()).toContain("12 400,00");
  });

  it("names why the engine cannot value a row and leaves it out of the package", async () => {
    sheet({
      store: storeOf([{ name: "desk", rows: [row()] }]),
      valueRows: async (rows) => rows.map(() => listed({ Source: "Unavailable", Refusal: "InvalidVolatility" })),
    });

    await waitFor(() => expect(cell("source", 1)).toHaveTextContent(i18next.t("sheets.refusals.InvalidVolatility")));
    expect(totals()).toContain(i18next.t("sheets.totals", { count: 0 }));
  });

  it("says when the engine refuses the sheet", async () => {
    sheet({
      store: storeOf([{ name: "desk", rows: [row()] }]),
      valueRows: async () => Promise.reject(new Error("too many rows")),
    });

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("sheets.notValued"));
  });

  it("marks what it cannot read and does not ask the engine for that row", async () => {
    const valueRows = vi.fn(async () => []);
    sheet({
      valueRows,
      store: storeOf([{ name: "desk", rows: [row({ strike: "abc", expiryDate: "tomorrow", quantity: "-1" })] }]),
    });

    await waitFor(() => expect(cell("strike", 1)).toHaveAttribute("aria-invalid", "true"));
    expect(cell("expiry", 1)).toHaveAttribute("aria-invalid", "true");
    expect(cell("quantity", 1)).toHaveAttribute("aria-invalid", "true");
    expect(cell("volatility", 1)).toHaveAttribute("aria-invalid", "false");
    expect(valueRows).not.toHaveBeenCalled();
  });

  it("removes a row, brings it back with undo, removes it again with redo, and saves each time", async () => {
    const kept = [row(), row({ id: "s2", strike: "3200" })];
    const store = storeOf([{ name: "desk", rows: kept }]);
    sheet({ store });
    await waitFor(() => expect(strikes()).toEqual(["3000", "3200", ""]));

    click(button("removeRow", { row: 1 }));
    await waitFor(() => expect(store.save).toHaveBeenLastCalledWith([{ name: "desk", rows: [kept[1]] }]));
    click(button("undo"));
    await waitFor(() => expect(strikes()).toEqual(["3000", "3200", ""]));
    await waitFor(() => expect(store.save).toHaveBeenLastCalledWith([{ name: "desk", rows: kept }]));
    click(button("redo"));
    await waitFor(() => expect(strikes()).toEqual(["3200", ""]));
  });

  it("keeps several named sheets, one shown at a time", async () => {
    const store = storeOf([{ name: "desk", rows: [row()] }]);
    sheet({ store });
    await waitFor(() => expect(strikes()).toEqual(["3000", ""]));

    click(button("addSheet"));
    expect(strikes()).toEqual([""]);
    const name = screen.getByLabelText(i18next.t("sheets.name"));
    expect(name).toHaveValue(i18next.t("sheets.sheet", { number: 2 }));
    fireEvent.change(name, { target: { value: " Gamma " } });
    fireEvent.blur(name);
    await waitFor(() =>
      expect(store.save).toHaveBeenLastCalledWith([
        { name: "desk", rows: [row()] },
        { name: "Gamma", rows: [] },
      ]),
    );

    click(screen.getByRole("radio", { name: i18next.t("sheets.sheet", { number: 1 }) }));
    expect(strikes()).toEqual(["3000", ""]);
    click(screen.getByRole("radio", { name: "Gamma" }));
    click(button("removeSheet"));
    expect(strikes()).toEqual(["3000", ""]);
    expect(screen.queryByRole("radio", { name: "Gamma" })).toBeNull();
  });

  it("sends a row or the whole package to the ticket, without its values", async () => {
    const rows = [row(), row({ id: "s2", strike: "3200" })];
    const { onCalculate } = sheet({ store: storeOf([{ name: "desk", rows }]) });
    await waitFor(() => expect(strikes()).toHaveLength(3));

    click(button("calculateRow", { row: 2 }));
    expect(onCalculate).toHaveBeenLastCalledWith([rows[1]]);
    click(button("calculatePackage"));
    expect(onCalculate).toHaveBeenLastCalledWith(rows);
  });

  it("adds the options sent from the chain after the rows kept, once the sheet was read", async () => {
    const onAdded = vi.fn();
    const store = storeOf([{ name: "desk", rows: [row()] }]);
    sheet({ store, rowsToAdd: [row({ id: "s9", strike: "3500" })], onAdded });

    await waitFor(() => expect(strikes()).toEqual(["3000", "3500", ""]));
    expect(onAdded).toHaveBeenCalledOnce();
  });

  it("saves a change made just before leaving, and reads it back at the next visit", async () => {
    let kept: PricingSheet[] = [{ name: "desk", rows: [row(), row({ id: "s2", strike: "3200" })] }];
    const store = {
      read: async () => kept,
      save: vi.fn(async (sheets: PricingSheet[]) => {
        kept = sheets;
      }),
    };
    const { unmount } = sheet({ store, saveDelayInMilliseconds: 60_000 });
    await waitFor(() => expect(strikes()).toHaveLength(3));
    click(button("removeRow", { row: 1 }));
    expect(store.save).not.toHaveBeenCalled();
    unmount();

    sheet({ store });
    await waitFor(() => expect(strikes()).toEqual(["3200", ""]));
  });

  it("keeps working from the browser copy when the gateway cannot read the sheets", async () => {
    window.localStorage.setItem(pricingSheetStorageKey, JSON.stringify([row({ strike: "2800" })]));
    sheet({ store: { ...storeOf(null), read: async () => Promise.reject(new Error("offline")) } });

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(i18next.t("sheets.unread"));
    expect(alert).toHaveTextContent(i18next.t("sheets.keptHere"));
    expect(strikes()).toEqual(["2800", ""]);
  });

  it("says a sheet could not be saved, and stops saying it once a save goes through", async () => {
    const store = storeOf([{ name: "desk", rows: [row()] }]);
    store.save.mockRejectedValueOnce(new Error("offline"));
    sheet({ store });
    await waitFor(() => expect(strikes()).toHaveLength(2));

    click(button("addSheet"));
    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("sheets.unsaved"));
    click(button("removeSheet"));
    await waitFor(() => expect(screen.queryByRole("alert")).toBeNull());
  });
});
