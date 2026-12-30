import type { ColDef, ColGroupDef } from "ag-grid-community";
import { figureColumnsOf, widestFiguresOf, widthForFigure, widthsThatOnlyGrow, withFigureWidths } from "./figureWidths";

type Row = { strike: number; bid: number | null; decimals: number };

const price = (value: number, decimals: number) =>
  new Intl.NumberFormat("fr-FR", { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(value);

const bid: ColDef<Row> = {
  colId: "call-BidPrice",
  type: "rightAligned",
  valueGetter: (params) => params.data?.bid,
  valueFormatter: (params) => (params.value == null ? "" : price(params.value as number, params.data?.decimals ?? 2)),
  minWidth: 60,
  width: 70,
};

const columns: (ColDef<Row> | ColGroupDef<Row>)[] = [
  { headerName: "Calls", children: [{ headerName: "Market", children: [bid] }] },
  { colId: "call-Signal", valueGetter: () => "▲ Achat", valueFormatter: () => "▲ Achat" },
  { colId: "strike", field: "strike", minWidth: 100 },
];

const rows: Row[] = [
  { strike: 40_000, bid: 5_210.5, decimals: 2 },
  { strike: 45_000, bid: 2_639.73645, decimals: 8 },
  { strike: 50_000, bid: null, decimals: 2 },
  { strike: 55_000, bid: Number.NaN, decimals: 2 },
];

describe("figure widths", () => {
  it("gives a figure the width of its characters and the padding of its cell, in steps of eight pixels", () => {
    expect(widthForFigure("")).toBe(24);
    expect(widthForFigure("1 375,00")).toBe(80);
    expect(widthForFigure("12 949,60")).toBe(88);
  });

  it("reads the numeric columns of every group and leaves the others", () => {
    expect(figureColumnsOf(columns).map((column) => column.colId)).toEqual(["call-BidPrice"]);
  });

  it("sizes a column on its longest figure as the grid writes it, a smaller price with more decimals included", () => {
    expect(widestFiguresOf(rows, figureColumnsOf(columns))).toEqual({
      "call-BidPrice": widthForFigure(price(2_639.73645, 8)),
    });
    expect(widestFiguresOf([rows[0] as Row], figureColumnsOf(columns))).toEqual({
      "call-BidPrice": widthForFigure(price(5_210.5, 2)),
    });
  });

  it("measures nothing in a column without a figure", () => {
    expect(widestFiguresOf([rows[2] as Row, rows[3] as Row], figureColumnsOf(columns))).toEqual({});
  });

  it("widens only the columns whose figures need more than their minimum, everywhere in the groups", () => {
    const widened = withFigureWidths(columns, { "call-BidPrice": 120, strike: 10 });
    const group = widened[0] as ColGroupDef<Row>;
    const market = group.children[0] as ColGroupDef<Row>;

    expect(market.children[0]).toMatchObject({ colId: "call-BidPrice", minWidth: 120, width: 120 });
    expect(widened[1]).toBe(columns[1]);
    expect(widened[2]).toBe(columns[2]);
    expect(withFigureWidths([bid], { "call-BidPrice": 50 })[0]).toBe(bid);
    expect(withFigureWidths([{ ...bid, width: 200 }], { "call-BidPrice": 120 })[0]).toMatchObject({ width: 200 });
  });
});

describe("widths held while the prices stream", () => {
  it("grow with a longer figure, never shrink, and stay the same object when nothing grew", () => {
    const first = widthsThatOnlyGrow(null, "btc-december", { bid: 80, ask: 88 });
    expect(first.widths).toEqual({ bid: 80, ask: 88 });
    expect(widthsThatOnlyGrow(first, "btc-december", { bid: 72, ask: 88 })).toBe(first);

    const grown = widthsThatOnlyGrow(first, "btc-december", { bid: 96, delta: 64 });
    expect(grown.widths).toEqual({ bid: 96, ask: 88, delta: 64 });
  });

  it("start again on another chain", () => {
    const held = widthsThatOnlyGrow(null, "btc-december", { bid: 96 });
    expect(widthsThatOnlyGrow(held, "doge-december", { bid: 64 })).toEqual({
      chain: "doge-december",
      widths: { bid: 64 },
    });
  });
});
