import type { CellClassParams, ColDef, ColGroupDef, ValueFormatterParams, ValueGetterParams } from "ag-grid-community";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import { type ChainColumnOptions, chainColumns } from "./ChainGrid";
import type { OptionalColumnSet } from "./chainLayout";
import type { TradeSignal } from "./marketPosition";
import type { OptionSideValues, StrikeRow } from "./strikeRows";

type Column = ColDef<StrikeRow>;
type ClassRule = (params: CellClassParams<StrikeRow>) => boolean;

const everySet: OptionalColumnSet[] = [
  "signals",
  "quantities",
  "impliedVolatilities",
  "ticks",
  "delta",
  "greeks",
  "markVolatility",
  "deskFair",
];

function side(values: Partial<OptionSideValues>): OptionSideValues {
  return {
    TheoreticalValue: Number.NaN,
    Delta: Number.NaN,
    Gamma: Number.NaN,
    Vega: Number.NaN,
    Theta: Number.NaN,
    Rho: Number.NaN,
    BidPrice: Number.NaN,
    AskPrice: Number.NaN,
    BidImpliedVolatility: Number.NaN,
    MidImpliedVolatility: Number.NaN,
    AskImpliedVolatility: Number.NaN,
    MarkImpliedVolatility: Number.NaN,
    TickSize: Number.NaN,
    BidAmount: Number.NaN,
    AskAmount: Number.NaN,
    ModelVolatility: Number.NaN,
    BidVenue: Number.NaN,
    AskVenue: Number.NaN,
    DeskFairValue: Number.NaN,
    DeskVolatility: Number.NaN,
    ...values,
  };
}

function row(values: Partial<StrikeRow> = {}): StrikeRow {
  return { strike: 60_000, call: null, put: null, moneyness: "at-the-money", ...values };
}

function columnsOf(
  shownColumnSets?: ChainColumnOptions["shownColumnSets"],
  columnWidths?: ChainColumnOptions["columnWidths"],
  signalThresholdInTicks?: number,
  isMarketReliable?: boolean,
  forward?: number,
  onRequestQuote?: ChainColumnOptions["onRequestQuote"],
) {
  return chainColumns(i18next.t, formattersFor("fr"), {
    shownColumnSets,
    columnWidths,
    signalThresholdInTicks,
    isMarketReliable,
    forward,
    onRequestQuote,
  });
}

function leaves(columns: (Column | ColGroupDef<StrikeRow>)[]): Column[] {
  return columns.flatMap((column) =>
    "children" in column ? leaves(column.children as (Column | ColGroupDef<StrikeRow>)[]) : [column],
  );
}

function columnOf(colId: string, columns = columnsOf(everySet)): Column {
  const found = leaves(columns).find((column) => column.colId === colId);
  if (!found) {
    throw new Error(`no column ${colId}`);
  }
  return found;
}

function ruleOf(column: Column, name: string): ClassRule {
  const rule = (column.cellClassRules as Record<string, ClassRule | undefined>)[name];
  if (!rule) {
    throw new Error(`no rule ${name} on ${column.colId}`);
  }
  return rule;
}

const cell = (data: StrikeRow | undefined, value?: unknown) => ({ data, value }) as CellClassParams<StrikeRow>;
const measuredValue = (column: Column, data: StrikeRow | undefined) =>
  (column.valueGetter as (params: ValueGetterParams<StrikeRow>) => unknown)({ data } as ValueGetterParams<StrikeRow>);
const formatted = (column: Column, value: unknown) =>
  (column.valueFormatter as (params: ValueFormatterParams<StrikeRow>) => string)({
    value,
  } as ValueFormatterParams<StrikeRow>);
const signal = (action: "buy" | "sell", edgeInTicks: number, edgeInDollars: number): TradeSignal => ({
  action,
  price: 100,
  amount: 1,
  edgeInTicks,
  edgeInDollars,
});

describe("chain columns", () => {
  it("groups the calls, the strike and the puts, the puts mirroring the calls around the strike", () => {
    const columns = columnsOf(["quantities"]);
    const [calls, strike, puts] = columns as [ColGroupDef<StrikeRow>, Column, ColGroupDef<StrikeRow>];

    expect([calls.headerClass, strike.headerClass, puts.headerClass]).toEqual([
      "header-calls",
      "header-strike",
      "header-puts",
    ]);
    expect(strike.field).toBe("strike");
    expect(strike.cellClass).toBe("cell-strike");
    const callIds = leaves([calls]).map((column) => column.colId);
    const putIds = leaves([puts]).map((column) => column.colId);
    expect(callIds).toEqual([
      "call-BidAmount",
      "call-BidPrice",
      "call-AskPrice",
      "call-AskAmount",
      "call-TheoreticalValue",
    ]);
    expect(putIds).toEqual(["put-TheoreticalValue", "put-AskAmount", "put-AskPrice", "put-BidPrice", "put-BidAmount"]);
  });

  it("reads each measure from the side of its column and nothing without a row", () => {
    const data = row({ call: side({ BidPrice: 3_590 }), put: side({ BidPrice: 2_780 }) });

    expect(measuredValue(columnOf("call-BidPrice"), data)).toBe(3_590);
    expect(measuredValue(columnOf("put-BidPrice"), data)).toBe(2_780);
    expect(measuredValue(columnOf("call-BidPrice"), undefined)).toBeUndefined();
    expect(measuredValue(columnOf("call-BidPrice"), row())).toBeUndefined();
  });

  it("formats prices, amounts, greeks, gamma and volatilities each their own way, and leaves an unknown value empty", () => {
    expect(formatted(columnOf("call-BidPrice"), 3_600)).toMatch(/^3\s600,00$/);
    expect(formatted(columnOf("call-TheoreticalValue"), 12.5)).toBe("12,50");
    expect(formatted(columnOf("call-BidAmount"), 12.5)).toBe(formattersFor("fr").amount.format(12.5));
    expect(formatted(columnOf("call-Delta"), 0.523)).toBe(formattersFor("fr").greek.format(0.523));
    expect(formatted(columnOf("call-Gamma"), 0.000_012)).toBe(formattersFor("fr").gamma.format(0.000_012));
    expect(formatted(columnOf("call-BidImpliedVolatility"), 0.55)).toMatch(/^55,0\s%$/);
    expect(formatted(columnOf("call-DeskVolatility"), 0.6)).toMatch(/^60,0\s%$/);
    expect(formatted(columnOf("call-BidPrice"), Number.NaN)).toBe("");
    expect(formatted(columnOf("call-BidPrice"), null)).toBe("");
    expect(formatted(columnOf("call-BidPrice"), undefined)).toBe("");
  });

  it("flashes only the bid, the ask and the theoretical value, and compares what is displayed", () => {
    expect(
      ["BidPrice", "AskPrice", "TheoreticalValue"].map((measure) => columnOf(`call-${measure}`).enableCellChangeFlash),
    ).toEqual([true, true, true]);
    expect(
      ["BidAmount", "Delta", "BidImpliedVolatility"].map(
        (measure) => columnOf(`call-${measure}`).enableCellChangeFlash,
      ),
    ).toEqual([false, false, false]);
    expect(columnOf("call-BidPrice").equals?.(Number.NaN, Number.NaN)).toBe(true);
    expect(columnOf("call-BidPrice").type).toBe("rightAligned");
  });

  it("marks the side that is in the money", () => {
    const call = columnOf("call-BidPrice");
    const put = columnOf("put-BidPrice");

    expect(ruleOf(call, "cell-in-the-money")(cell(row({ moneyness: "in-the-money-call" })))).toBe(true);
    expect(ruleOf(put, "cell-in-the-money")(cell(row({ moneyness: "in-the-money-call" })))).toBe(false);
    expect(ruleOf(put, "cell-in-the-money")(cell(row({ moneyness: "in-the-money-put" })))).toBe(true);
    expect(ruleOf(call, "cell-in-the-money")(cell(row({ moneyness: "in-the-money-put" })))).toBe(false);
    expect(ruleOf(call, "cell-in-the-money")(cell(row({ moneyness: "at-the-money" })))).toBe(false);
    expect(ruleOf(call, "cell-in-the-money")(cell(undefined))).toBe(false);
  });

  it("tells each column what it shows: theoretical value, bid, ask, amounts and volatilities", () => {
    const flags = (colId: string) =>
      ["cell-theoretical-value", "cell-bid", "cell-ask", "cell-amount", "cell-volatility"].filter((name) =>
        ruleOf(columnOf(colId), name)(cell(row())),
      );

    expect(flags("call-TheoreticalValue")).toEqual(["cell-theoretical-value"]);
    expect(flags("call-BidPrice")).toEqual(["cell-bid"]);
    expect(flags("put-AskPrice")).toEqual(["cell-ask"]);
    expect(flags("call-BidAmount")).toEqual(["cell-amount"]);
    expect(flags("call-AskAmount")).toEqual(["cell-amount"]);
    expect(flags("call-MarkImpliedVolatility")).toEqual(["cell-volatility"]);
    expect(flags("call-Delta")).toEqual([]);
  });

  it("marks a theoretical value outside the market, only on the theoretical value column", () => {
    const value = columnOf("call-TheoreticalValue");
    const offMarket = (values: Partial<OptionSideValues> | null) =>
      ruleOf(value, "cell-off-market")(cell(row({ call: values === null ? null : side(values) })));

    expect(offMarket({ TheoreticalValue: 90, BidPrice: 100, AskPrice: 110 })).toBe(true);
    expect(offMarket({ TheoreticalValue: 120, BidPrice: 100, AskPrice: 110 })).toBe(true);
    expect(offMarket({ TheoreticalValue: 105, BidPrice: 100, AskPrice: 110 })).toBe(false);
    expect(offMarket({ TheoreticalValue: 100, BidPrice: 100, AskPrice: 110 })).toBe(false);
    expect(offMarket({ TheoreticalValue: 110, BidPrice: 100, AskPrice: 110 })).toBe(false);
    expect(offMarket({ TheoreticalValue: 90, BidPrice: 0, AskPrice: 110 })).toBe(false);
    expect(offMarket({ TheoreticalValue: 120, BidPrice: 100, AskPrice: 0 })).toBe(false);
    expect(offMarket({ TheoreticalValue: Number.NaN, BidPrice: 100, AskPrice: 110 })).toBe(false);
    expect(offMarket(null)).toBe(false);
    expect(
      ruleOf(
        columnOf("call-BidPrice"),
        "cell-off-market",
      )(cell(row({ call: side({ TheoreticalValue: 90, BidPrice: 100, AskPrice: 110 }) }))),
    ).toBe(false);
  });

  it("marks a crossed market on the bid and the ask only", () => {
    const crossed = row({
      call: side({ BidPrice: 120, AskPrice: 110, TheoreticalValue: 115, BidVenue: 1, AskVenue: 2 }),
    });
    const normal = row({
      call: side({ BidPrice: 100, AskPrice: 110, TheoreticalValue: 105, BidVenue: 1, AskVenue: 2 }),
    });

    expect(ruleOf(columnOf("call-BidPrice"), "cell-crossed")(cell(crossed))).toBe(true);
    expect(ruleOf(columnOf("call-AskPrice"), "cell-crossed")(cell(crossed))).toBe(true);
    expect(ruleOf(columnOf("call-TheoreticalValue"), "cell-crossed")(cell(crossed))).toBe(false);
    expect(ruleOf(columnOf("call-BidPrice"), "cell-crossed")(cell(normal))).toBe(false);
    expect(ruleOf(columnOf("call-BidPrice"), "cell-crossed")(cell(row()))).toBe(false);
  });

  it("keeps the widths the trader chose and the default widths otherwise", () => {
    const columns = columnsOf(everySet, { "call-BidPrice": 140, strike: 120 });

    expect(columnOf("call-BidPrice", columns).width).toBe(140);
    expect(columnOf("put-BidPrice", columns).width).toBe(columnOf("put-BidPrice").minWidth);
    expect((columns[1] as Column).width).toBe(120);
    expect((columnsOf(everySet)[1] as Column).width).toBe(100);
    expect((columnsOf(everySet)[1] as Column).minWidth).toBe(100);
  });

  it("shows the theoretical value against the market mid in ticks, coloured above and below", () => {
    const ticks = columnOf("call-VersusMidInTicks");

    expect(
      measuredValue(ticks, row({ call: side({ TheoreticalValue: 107, BidPrice: 100, AskPrice: 110, TickSize: 1 }) })),
    ).toBeCloseTo(2);
    expect(measuredValue(ticks, row())).toBeUndefined();
    expect(formatted(ticks, 2)).toBe("+2");
    expect(formatted(ticks, -1.5)).toBe("-1,5");
    expect(formatted(ticks, Number.NaN)).toBe("");
    expect(ticks.equals?.(Number.NaN, Number.NaN)).toBe(true);
    expect([
      ruleOf(ticks, "cell-above-market")(cell(row(), 2)),
      ruleOf(ticks, "cell-below-market")(cell(row(), 2)),
    ]).toEqual([true, false]);
    expect([
      ruleOf(ticks, "cell-above-market")(cell(row(), -2)),
      ruleOf(ticks, "cell-below-market")(cell(row(), -2)),
    ]).toEqual([false, true]);
    expect([
      ruleOf(ticks, "cell-above-market")(cell(row(), 0)),
      ruleOf(ticks, "cell-below-market")(cell(row(), 0)),
    ]).toEqual([false, false]);
    expect([
      ruleOf(ticks, "cell-above-market")(cell(row(), undefined)),
      ruleOf(ticks, "cell-below-market")(cell(row(), undefined)),
    ]).toEqual([false, false]);
  });

  it("signals only the out-of-the-money side of the forward, and only on a reliable market", () => {
    const quoted = side({
      TheoreticalValue: 112,
      BidPrice: 100,
      AskPrice: 105,
      TickSize: 1,
      BidAmount: 1,
      AskAmount: 1,
    });
    const data = (strike: number) => row({ strike, call: quoted, put: quoted });
    const columns = columnsOf(everySet, {}, 2, true, 60_000);

    expect(measuredValue(columnOf("call-TradeSignal", columns), data(65_000))).not.toBeNull();
    expect(measuredValue(columnOf("call-TradeSignal", columns), data(55_000))).toBeNull();
    expect(measuredValue(columnOf("put-TradeSignal", columns), data(55_000))).not.toBeNull();
    expect(measuredValue(columnOf("put-TradeSignal", columns), data(65_000))).toBeNull();
    expect(
      measuredValue(columnOf("call-TradeSignal", columnsOf(everySet, {}, 2, false, 60_000)), data(65_000)),
    ).toBeNull();
    expect(measuredValue(columnOf("call-TradeSignal", columnsOf(everySet)), data(55_000))).not.toBeNull();
    expect(measuredValue(columnOf("call-TradeSignal", columns), undefined)).toBeNull();
  });

  it("describes a signal with its direction and its signed edge, and compares signals by what they show", () => {
    const signals = columnOf("call-TradeSignal");

    expect(formatted(signals, signal("buy", 2.5, 2.5))).toBe("▲ Achat +2,5");
    expect(formatted(signals, signal("sell", -1, -1))).toBe("▼ Vente -1");
    expect(formatted(signals, null)).toBe("");
    expect(signals.equals?.(signal("buy", 2.5, 2.5), { ...signal("buy", 2.5, 2.5), price: 99 })).toBe(true);
    expect(signals.equals?.(signal("buy", 2.5, 2.5), signal("sell", 2.5, 2.5))).toBe(false);
    expect(signals.headerTooltip).toBe(i18next.t("signal.columnHelp"));
  });

  it("colours a signal at the trader's threshold, and an edge below it near or far", () => {
    const signals = columnOf("call-TradeSignal", columnsOf(everySet, {}, 2));
    const classes = (edge: TradeSignal | null) =>
      ["cell-signal-buy", "cell-signal-sell", "cell-edge-near", "cell-edge-far"].filter((name) =>
        ruleOf(signals, name)(cell(row(), edge)),
      );

    expect(classes(signal("buy", 2, 2))).toEqual(["cell-signal-buy"]);
    expect(classes(signal("sell", 3, 3))).toEqual(["cell-signal-sell"]);
    expect(classes(signal("buy", 1.5, 1.5))).toEqual(["cell-edge-near"]);
    expect(classes(signal("buy", -1.9, -1.9))).toEqual(["cell-edge-near"]);
    expect(classes(signal("sell", -2, -2))).toEqual(["cell-edge-far"]);
    expect(classes(signal("buy", -5, -5))).toEqual(["cell-edge-far"]);
    expect(classes(null)).toEqual([]);
    expect(classes(signal("buy", 3, 3))).toHaveLength(1);
    const lowThreshold = columnOf("call-TradeSignal", columnsOf(everySet, {}, 1));
    expect(ruleOf(lowThreshold, "cell-signal-buy")(cell(row(), signal("buy", 1.5, 1.5)))).toBe(true);
  });

  it("adds a request for stream button on each side only when the desk can request prices", () => {
    const withoutRequests = leaves(columnsOf(["quantities"])).map((column) => column.colId);
    const onRequestQuote = vi.fn();
    const columns = columnsOf(["quantities"], {}, 2, true, Number.NaN, onRequestQuote);
    const ids = leaves(columns).map((column) => column.colId);

    expect(withoutRequests).not.toContain("call-RequestQuote");
    expect(ids.indexOf("call-RequestQuote")).toBe(ids.indexOf("call-TheoreticalValue") + 1);
    expect(ids.indexOf("put-RequestQuote")).toBe(ids.indexOf("put-TheoreticalValue") - 1);
    const request = columnOf("put-RequestQuote", columns);
    expect([
      request.width,
      request.minWidth,
      request.maxWidth,
      request.resizable,
      request.sortable,
      request.cellClass,
    ]).toEqual([52, 52, 52, false, false, "cell-request-quote"]);
    const parameters = request.cellRendererParams as {
      side: string;
      label: (strike: number) => string;
      onRequestQuote: unknown;
    };
    expect(parameters.side).toBe("put");
    expect(parameters.onRequestQuote).toBe(onRequestQuote);
    expect(parameters.label(60_000)).toMatch(/^Demander un prix sur le Put 60\s000 · RFS$/);
    expect(
      (columnOf("call-RequestQuote", columns).cellRendererParams as { label: (strike: number) => string }).label(
        60_000,
      ),
    ).toMatch(/^Demander un prix sur le Call /);
  });

  it("nests each side in market, model and greeks groups that fold to their essential column", () => {
    const [calls] = columnsOf(everySet) as ColGroupDef<StrikeRow>[];
    const families = (calls?.children ?? []) as ColGroupDef<StrikeRow>[];

    expect(families.filter((group) => "groupId" in group).map((group) => group.groupId)).toEqual([
      "call-market",
      "call-model",
      "call-greeks",
    ]);
    expect(families.every((group) => !("groupId" in group) || group.openByDefault)).toBe(true);
    const shownWhenFolded = families
      .filter((group) => "groupId" in group)
      .flatMap((group) => (group.children as Column[]).filter((column) => column.columnGroupShow !== "open"))
      .map((column) => column.colId);
    expect(shownWhenFolded).toEqual(["call-BidPrice", "call-AskPrice", "call-TheoreticalValue", "call-Delta"]);
  });
});
