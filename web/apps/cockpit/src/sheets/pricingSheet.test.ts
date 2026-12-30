import {
  emptySheetRow,
  gatewayPricingSheetStore,
  isBlank,
  isComplete,
  mostSheetRows,
  mostSheets,
  packagePriceWithin,
  readPricingSheets,
  type SheetRow,
  type SheetRowValue,
  sheetsToSave,
  sheetTotalsOf,
  signedQuantityOf,
  wireRowOf,
  withTrailingBlankRow,
} from "./pricingSheet";

const row = (overrides: Partial<SheetRow> = {}): SheetRow => ({
  id: "r1",
  underlyingSymbol: "btc",
  expiryDate: "2026-12-25",
  strike: "60000",
  right: "Call",
  quantity: "2",
  side: "Buy",
  volatility: "",
  ...overrides,
});

const value = (overrides: Partial<SheetRowValue> = {}): SheetRowValue => ({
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

describe("pricing sheet", () => {
  it("starts a new row with the chain of the row above and one contract bought", () => {
    expect(emptySheetRow("r2", row({ right: "Put" }))).toEqual({
      id: "r2",
      underlyingSymbol: "btc",
      expiryDate: "2026-12-25",
      strike: "",
      right: "Put",
      quantity: "1",
      side: "Buy",
      volatility: "",
    });
    expect(emptySheetRow("r1")).toMatchObject({ underlyingSymbol: "", expiryDate: "", right: "Call" });
  });

  it("values a row only once its underlying, expiry, strike and quantity are given", () => {
    expect(isComplete(row())).toBe(true);
    expect(isComplete(row({ strike: "62 000" }))).toBe(false);
    expect(isComplete(row({ strike: "61500,5" }))).toBe(true);
    expect(isComplete(row({ underlyingSymbol: " " }))).toBe(false);
    expect(isComplete(row({ expiryDate: "25/12/2026" }))).toBe(false);
    expect(isComplete(row({ strike: "0" }))).toBe(false);
    expect(isComplete(row({ quantity: "-1" }))).toBe(false);
    expect(isComplete(row({ quantity: "" }))).toBe(false);
    expect(isComplete(row({ volatility: "62.5" }))).toBe(true);
    expect(isComplete(row({ volatility: "high" }))).toBe(false);
  });

  it("counts a row as typed once it has a strike, whatever chain it inherited", () => {
    expect(isBlank(emptySheetRow("r1"))).toBe(true);
    expect(isBlank(emptySheetRow("r1", row()))).toBe(true);
    expect(isBlank(row({ strike: " " }))).toBe(true);
    expect(isBlank(row())).toBe(false);
  });

  it("sends the engine the terms, symbol in capitals and strike as a number", () => {
    expect(wireRowOf(row({ strike: "61500,5" }))).toEqual({
      UnderlyingSymbol: "BTC",
      ExpiryDate: "2026-12-25",
      Strike: 61_500.5,
      Right: "Call",
      Volatility: null,
    });
    expect(Number.isNaN(wireRowOf(row({ strike: "" })).Strike)).toBe(true);
  });

  it("adds up the package at the desk fair, a sold row counting against", () => {
    const rows = [row(), row({ id: "r2", side: "Sell", quantity: "1" }), row({ id: "r3" })];
    const values = [
      value(),
      value({ DeskFairValue: 1_000, Delta: 0.2, Vega: 50, Theta: -40, Gamma: 0.00005 }),
      undefined,
    ];

    const totals = sheetTotalsOf(rows, values);

    expect(totals.premium).toBeCloseTo(2 * 3_100 - 1_000);
    expect(totals.delta).toBeCloseTo(2 * 0.5 - 0.2);
    expect(totals.gamma).toBeCloseTo(2 * 0.0001 - 0.00005);
    expect(totals.vega).toBeCloseTo(2 * 70 - 50);
    expect(totals.theta).toBeCloseTo(2 * -90 + 40);
    expect(totals.rowsValued).toBe(2);
    expect(signedQuantityOf(row({ side: "Sell", quantity: "3" }))).toBe(-3);
    expect(signedQuantityOf(row({ quantity: "x" }))).toBe(0);
  });

  it("counts a hundred units per index contract in every total, however the symbol was typed", () => {
    const [coin, index] = ["btc", " spx "].map((underlyingSymbol) =>
      sheetTotalsOf([row({ underlyingSymbol })], [value()]),
    );

    for (const total of ["premium", "delta", "gamma", "vega", "theta"] as const) {
      expect(coin?.[total]).not.toBe(0);
      expect(index?.[total]).toBeCloseTo(100 * (coin?.[total] ?? Number.NaN), 6);
    }
  });

  it("leaves unavailable rows out of the package", () => {
    const totals = sheetTotalsOf([row()], [value({ Source: "Unavailable", Refusal: "NoSurface" })]);

    expect(totals).toEqual({ premium: 0, delta: 0, gamma: 0, vega: 0, theta: 0, grossVega: 0, rowsValued: 0 });
  });

  it("sends the volatility typed in percent as a fraction, and none for the volatility of the desk", () => {
    expect(wireRowOf(row({ volatility: "62.5" })).Volatility).toBeCloseTo(0.625);
    expect(wireRowOf(row({ volatility: " " })).Volatility).toBeNull();
  });

  it("prices a package around its fair by volatility points on the vega of every leg, a sold leg adding to it", () => {
    const totals = sheetTotalsOf([row({ quantity: "1" }), row({ side: "Sell", quantity: "2" })], [value(), value()]);

    expect(totals.grossVega).toBe(210);
    expect(packagePriceWithin(totals, 0.5)).toEqual({ bid: -3_205, fair: -3_100, ask: -2_995 });
  });

  it("always ends a sheet with one blank row on the chain of the row above, within the sheet limit", () => {
    const opened = withTrailingBlankRow([row()], () => "new");
    expect(opened.map(({ id }) => id)).toEqual(["r1", "new"]);
    expect(opened[1]).toMatchObject({ underlyingSymbol: "btc", strike: "" });
    expect(withTrailingBlankRow(opened, () => "other")).toEqual(opened);
    expect(withTrailingBlankRow([], () => "new")).toHaveLength(1);
    const full = Array.from({ length: mostSheetRows + 5 }, (_, index) => row({ id: `r${index}` }));
    expect(withTrailingBlankRow(full, () => "new")).toEqual(full.slice(0, mostSheetRows));
    expect(sheetsToSave([{ name: "desk", rows: opened }])).toEqual([{ name: "desk", rows: [row()] }]);
  });

  it("reads the sheets kept, the single sheet of the earlier desk included, dropping what it cannot read", () => {
    const { volatility: _, ...earlier } = row();
    const saved = [earlier, { id: "x" }, null, row({ side: "Short" as never }), row({ id: "r3", right: "Put" })];

    expect(readPricingSheets(JSON.stringify(saved))).toEqual([
      { name: "desk", rows: [row(), row({ id: "r3", right: "Put" })] },
    ]);
    expect(
      readPricingSheets(
        JSON.stringify([
          { name: "Gamma", rows: [row({ volatility: "61" })] },
          { name: " ", rows: 3 },
        ]),
      ),
    ).toEqual([
      { name: "Gamma", rows: [row({ volatility: "61" })] },
      { name: "desk", rows: [] },
    ]);
    const tooMany = Array.from({ length: mostSheets + 2 }, () => ({ name: "one", rows: [] }));
    expect(readPricingSheets(JSON.stringify(tooMany))).toHaveLength(mostSheets);
    for (const unreadable of ["{", "[]", "[3]", JSON.stringify({ rows: [] }), null]) {
      expect(readPricingSheets(unreadable)).toEqual([]);
    }
  });

  it("reads every sheet the gateway keeps and saves them with the anti-forgery header", async () => {
    const sheets = [
      { name: "desk", rows: [row()] },
      { name: "other", rows: [] },
    ];
    const fetch = vi.fn(async (_path: string, init?: RequestInit) =>
      init?.method === "PUT"
        ? new Response(null, { status: 204 })
        : new Response(JSON.stringify(sheets), { status: 200 }),
    );
    vi.stubGlobal("fetch", fetch);

    expect(await gatewayPricingSheetStore.read()).toEqual(sheets);
    await gatewayPricingSheetStore.save(sheets);

    const put = fetch.mock.calls.find(([, init]) => init?.method === "PUT");
    expect(put?.[0]).toBe("/bff/pricing-sheets");
    expect(JSON.parse(String(put?.[1]?.body))).toEqual(sheets);
    expect((put?.[1]?.headers as Record<string, string> | undefined)?.["X-CSRF"]).toBe("1");
    vi.unstubAllGlobals();
  });

  it("has nothing to open when the gateway keeps no sheet", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response("[]", { status: 200 })),
    );

    expect(await gatewayPricingSheetStore.read()).toBeNull();
    vi.unstubAllGlobals();
  });
});
