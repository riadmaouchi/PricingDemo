import {
  emptySheetRow,
  gatewayPricingSheetStore,
  isBlank,
  isComplete,
  mostSheetRows,
  nextStrikeRow,
  readPricingSheet,
  type SheetRow,
  type SheetRowValue,
  sheetTotalsOf,
  signedQuantityOf,
  wireRowOf,
} from "./pricingSheet";

const row = (overrides: Partial<SheetRow> = {}): SheetRow => ({
  id: "r1",
  underlyingSymbol: "btc",
  expiryDate: "2026-12-25",
  strike: "60000",
  right: "Call",
  quantity: "2",
  side: "Buy",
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

    expect(totals).toEqual({ premium: 0, delta: 0, gamma: 0, vega: 0, theta: 0, rowsValued: 0 });
  });

  it("copies a row onto the next strike, and keeps a strike it cannot read", () => {
    expect(nextStrikeRow(row(), "r2", 1_000)).toEqual(row({ id: "r2", strike: "61000" }));
    expect(nextStrikeRow(row({ strike: "" }), "r2", 1_000).strike).toBe("");
  });

  it("reads a saved sheet, dropping anything unreadable and keeping at most the sheet limit", () => {
    const saved = [row(), { id: "x" }, row({ id: "r2", side: "Short" as never }), row({ id: "r3", right: "Put" })];

    expect(readPricingSheet(JSON.stringify(saved)).map((kept) => kept.id)).toEqual(["r1", "r3"]);
    expect(
      readPricingSheet(
        JSON.stringify(Array.from({ length: mostSheetRows + 5 }, (_, index) => row({ id: `r${index}` }))),
      ),
    ).toHaveLength(mostSheetRows);
    expect(readPricingSheet("{")).toEqual([]);
    expect(readPricingSheet(JSON.stringify({ rows: [] }))).toEqual([]);
    expect(readPricingSheet(null)).toEqual([]);
  });

  it("reads the first sheet the gateway keeps, and saves the rows as the desk sheet with the anti-forgery header", async () => {
    const fetch = vi.fn(async (_path: string, init?: RequestInit) =>
      init?.method === "PUT"
        ? new Response(null, { status: 204 })
        : new Response(
            JSON.stringify([
              { name: "desk", rows: [row()] },
              { name: "other", rows: [] },
            ]),
            { status: 200 },
          ),
    );
    vi.stubGlobal("fetch", fetch);

    expect(await gatewayPricingSheetStore.read()).toEqual([row()]);
    await gatewayPricingSheetStore.save([row()]);

    const put = fetch.mock.calls.find(([, init]) => init?.method === "PUT");
    expect(put?.[0]).toBe("/bff/pricing-sheets");
    expect(JSON.parse(String(put?.[1]?.body))).toEqual([{ name: "desk", rows: [row()] }]);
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
