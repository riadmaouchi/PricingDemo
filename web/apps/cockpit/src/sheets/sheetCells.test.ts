import type { SheetRow } from "./pricingSheet";
import {
  copiedFigureOf,
  editableTextOf,
  expiryTyped,
  filledDown,
  rowWithCellCleared,
  rowWithCellTyped,
  type TypedCell,
} from "./sheetCells";

const row = (overrides: Partial<SheetRow> = {}): SheetRow => ({
  id: "r1",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: "60000",
  right: "Call",
  quantity: "2",
  side: "Buy",
  volatility: "",
  ...overrides,
});

describe("cells of the pricing sheet", () => {
  it.each<[TypedCell, string, "fr" | "en", string]>([
    ["underlyingSymbol", " eth ", "en", "ETH"],
    ["expiryDate", "2027-03-26", "fr", "2027-03-26"],
    ["strike", "61 500,5", "fr", "61500.5"],
    ["strike", "61,500.5", "en", "61500.5"],
    ["strike", "about 60", "en", "about 60"],
    ["quantity", "0,5", "fr", "0.5"],
    ["volatility", "62,5 %", "fr", "62.5"],
    ["volatility", "62.5%", "en", "62.5"],
    ["volatility", "62.5", "en", "62.5"],
    ["volatility", "about 60 %", "en", "about 60"],
    ["right", "P", "en", "Put"],
    ["right", "call", "fr", "Call"],
    ["right", "forward", "en", "Call"],
    ["side", "v", "fr", "Sell"],
    ["side", "Sell", "en", "Sell"],
    ["side", "a", "fr", "Buy"],
    ["side", "", "fr", "Buy"],
  ])("reads %s typed as %j in %s", (cell, text, language, read) => {
    expect(rowWithCellTyped(row(), cell, text, language)).toEqual(row({ [cell]: read }));
  });

  it("keeps the side and the right when they are cleared, since a row always has them", () => {
    expect(rowWithCellCleared(row({ side: "Sell" }), "side").side).toBe("Sell");
    expect(rowWithCellCleared(row({ right: "Put" }), "right").right).toBe("Put");
    expect(rowWithCellCleared(row(), "strike").strike).toBe("");
  });

  it("never keeps more characters than the gateway accepts", () => {
    expect(rowWithCellTyped(row(), "underlyingSymbol", "x".repeat(60), "en").underlyingSymbol).toHaveLength(40);
  });

  it("reads a date in the order of the language of the trader", () => {
    expect(expiryTyped("5/3/2027", "fr")).toBe("2027-03-05");
    expect(expiryTyped("5/3/2027", "en")).toBe("2027-05-03");
    expect(expiryTyped("26.03.2027", "fr")).toBe("2027-03-26");
    expect(expiryTyped("March", "en")).toBe("March");
  });

  it("writes amounts as the language of the trader reads them back", () => {
    expect(editableTextOf(row({ strike: "0.175" }), "strike", "fr")).toBe("0,175");
    expect(editableTextOf(row({ strike: "0.175" }), "strike", "en")).toBe("0.175");
    expect(editableTextOf(row({ expiryDate: "26.03" }), "expiryDate", "fr")).toBe("26.03");
    expect(copiedFigureOf(3_100.25, "fr")).toBe("3100,25");
    expect(copiedFigureOf(3_100.25, "en")).toBe("3100.25");
    expect(copiedFigureOf(Number.NaN, "en")).toBe("");
    expect(copiedFigureOf(undefined, "en")).toBe("");
  });

  it("fills down from the first selected row, or from the row above when one row is selected", () => {
    const rows = [row({ volatility: "60", strike: "1" }), row({ strike: "2" }), row({ strike: "3" })];

    const filled = filledDown(rows, { firstRow: 0, lastRow: 1, cells: ["volatility"] });
    expect(filled.map(({ volatility }) => volatility)).toEqual(["60", "60", ""]);
    expect(filled.map(({ strike }) => strike)).toEqual(["1", "2", "3"]);
    expect(filledDown(rows, { firstRow: 1, lastRow: 1, cells: ["strike"] }).map(({ strike }) => strike)).toEqual([
      "1",
      "1",
      "3",
    ]);
    expect(filledDown(rows, { firstRow: 0, lastRow: 0, cells: ["strike"] })).toEqual(rows);
  });
});
