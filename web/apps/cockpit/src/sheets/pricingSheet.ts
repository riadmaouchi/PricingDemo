import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { readFromGateway, replaceOnGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";

export type SheetSide = "Buy" | "Sell";

export type SheetRight = "Call" | "Put";

export type SheetRow = {
  id: string;
  underlyingSymbol: string;
  expiryDate: string;
  strike: string;
  right: SheetRight;
  quantity: string;
  side: SheetSide;
  volatility: string;
};

export type PricingSheet = { name: string; rows: SheetRow[] };

export type SheetRowValue = Wire.PricingSheetValueMessage;

export type SheetTotals = {
  premium: number;
  delta: number;
  gamma: number;
  vega: number;
  theta: number;
  grossVega: number;
  rowsValued: number;
};

export const mostSheetRows = 500;

export const mostSheets = 20;

export const mostCharactersPerCell = 40;

export const firstSheetName = "desk";

export const pricingSheetStorageKey = "pricing-desk.pricing-sheet";

const expiryPattern = /^\d{4}-\d{2}-\d{2}$/;

export function emptySheetRow(id: string, template?: SheetRow): SheetRow {
  return {
    id,
    underlyingSymbol: template?.underlyingSymbol ?? "",
    expiryDate: template?.expiryDate ?? "",
    strike: "",
    right: template?.right ?? "Call",
    quantity: "1",
    side: "Buy",
    volatility: "",
  };
}

export function positiveNumberOf(text: string): number | null {
  const normalized = text.trim().replace(",", ".");
  const value = Number(normalized);
  return normalized !== "" && Number.isFinite(value) && value > 0 ? value : null;
}

export function isComplete(row: SheetRow): boolean {
  return (
    row.underlyingSymbol.trim() !== "" &&
    expiryPattern.test(row.expiryDate) &&
    positiveNumberOf(row.strike) !== null &&
    positiveNumberOf(row.quantity) !== null &&
    (row.volatility.trim() === "" || positiveNumberOf(row.volatility) !== null)
  );
}

export function isBlank(row: SheetRow): boolean {
  return row.strike.trim() === "";
}

export function typedVolatilityOf(row: SheetRow): number | null {
  const inPercent = positiveNumberOf(row.volatility);
  return inPercent === null ? null : inPercent / 100;
}

export function wireRowOf(row: SheetRow): Wire.PricingSheetRowMessage {
  return {
    UnderlyingSymbol: row.underlyingSymbol.trim().toUpperCase(),
    ExpiryDate: row.expiryDate,
    Strike: positiveNumberOf(row.strike) ?? Number.NaN,
    Right: row.right,
    Volatility: typedVolatilityOf(row),
  };
}

export function signedQuantityOf(row: SheetRow): number {
  const quantity = positiveNumberOf(row.quantity) ?? 0;
  return row.side === "Buy" ? quantity : -quantity;
}

export function sheetTotalsOf(rows: readonly SheetRow[], values: readonly (SheetRowValue | undefined)[]): SheetTotals {
  const totals: SheetTotals = { premium: 0, delta: 0, gamma: 0, vega: 0, theta: 0, grossVega: 0, rowsValued: 0 };
  rows.forEach((row, index) => {
    const value = values[index];
    if (!value || value.Source === "Unavailable" || !Number.isFinite(value.DeskFairValue)) {
      return;
    }
    const units = unitsOf(row.underlyingSymbol.trim().toUpperCase(), signedQuantityOf(row));
    totals.premium += units * value.DeskFairValue;
    totals.delta += units * value.Delta;
    totals.gamma += units * value.Gamma;
    totals.vega += units * value.Vega;
    totals.theta += units * value.Theta;
    totals.grossVega += Math.abs(units * value.Vega);
    totals.rowsValued += 1;
  });
  return totals;
}

export function packagePriceWithin(totals: SheetTotals, marginInVolatilityPoints: number) {
  const margin = totals.grossVega * marginInVolatilityPoints;
  return { bid: totals.premium - margin, fair: totals.premium, ask: totals.premium + margin };
}

function isStoredRow(row: unknown): row is Omit<SheetRow, "volatility"> & { volatility?: unknown } {
  const candidate = row as SheetRow | null;
  return (
    typeof candidate === "object" &&
    candidate !== null &&
    [candidate.id, candidate.underlyingSymbol, candidate.expiryDate, candidate.strike, candidate.quantity].every(
      (cell) => typeof cell === "string",
    ) &&
    (candidate.right === "Call" || candidate.right === "Put") &&
    (candidate.side === "Buy" || candidate.side === "Sell")
  );
}

function storedRowsOf(rows: unknown): SheetRow[] {
  return Array.isArray(rows)
    ? rows
        .filter(isStoredRow)
        .slice(0, mostSheetRows)
        .map((row) => ({ ...row, volatility: typeof row.volatility === "string" ? row.volatility : "" }))
    : [];
}

function isStoredSheet(sheet: unknown): sheet is { name?: unknown; rows: unknown } {
  return typeof sheet === "object" && sheet !== null && "rows" in sheet;
}

export function storedSheetsOf(stored: unknown): PricingSheet[] {
  if (!Array.isArray(stored)) {
    return [];
  }
  const sheets = stored.filter(isStoredSheet);
  if (sheets.length === 0) {
    const rows = storedRowsOf(stored);
    return rows.length === 0 ? [] : [{ name: firstSheetName, rows }];
  }
  return sheets.slice(0, mostSheets).map((sheet) => ({
    name: typeof sheet.name === "string" && sheet.name.trim() !== "" ? sheet.name : firstSheetName,
    rows: storedRowsOf(sheet.rows),
  }));
}

export function readPricingSheets(stored: string | null): PricingSheet[] {
  try {
    return storedSheetsOf(JSON.parse(stored ?? "[]"));
  } catch {
    return [];
  }
}

export function withTrailingBlankRow(rows: readonly SheetRow[], newId: () => string): SheetRow[] {
  const kept = rows.slice(0, mostSheetRows);
  const last = kept.at(-1);
  return last && (isBlank(last) || kept.length === mostSheetRows) ? kept : [...kept, emptySheetRow(newId(), last)];
}

export function sheetsToSave(sheets: readonly PricingSheet[]): PricingSheet[] {
  return sheets.map((sheet) => ({ name: sheet.name, rows: sheet.rows.filter((row) => !isBlank(row)) }));
}

export type PricingSheetStore = {
  read: () => Promise<PricingSheet[] | null>;
  save: (sheets: PricingSheet[]) => Promise<void>;
};

export const pricingSheetsPath = "/bff/pricing-sheets";

export const gatewayPricingSheetStore: PricingSheetStore = {
  read: async () => {
    const sheets = storedSheetsOf(await readFromGateway(pricingSheetsPath));
    return sheets.length === 0 ? null : sheets;
  },
  save: (sheets) => replaceOnGateway(pricingSheetsPath, sheets),
};
