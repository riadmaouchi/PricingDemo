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
};

export type SheetRowValue = Wire.PricingSheetValueMessage;

export type SheetTotals = {
  premium: number;
  delta: number;
  gamma: number;
  vega: number;
  theta: number;
  rowsValued: number;
};

export const mostSheetRows = 500;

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
  };
}

function positiveNumberOf(text: string): number | null {
  const normalized = text.trim().replace(",", ".");
  const value = Number(normalized);
  return normalized !== "" && Number.isFinite(value) && value > 0 ? value : null;
}

export function isComplete(row: SheetRow): boolean {
  return (
    row.underlyingSymbol.trim() !== "" &&
    expiryPattern.test(row.expiryDate) &&
    positiveNumberOf(row.strike) !== null &&
    positiveNumberOf(row.quantity) !== null
  );
}

export function isBlank(row: SheetRow): boolean {
  return row.strike.trim() === "";
}

export function wireRowOf(row: SheetRow): Wire.PricingSheetRowMessage {
  return {
    UnderlyingSymbol: row.underlyingSymbol.trim().toUpperCase(),
    ExpiryDate: row.expiryDate,
    Strike: positiveNumberOf(row.strike) ?? Number.NaN,
    Right: row.right,
    Volatility: null,
  };
}

export function signedQuantityOf(row: SheetRow): number {
  const quantity = positiveNumberOf(row.quantity) ?? 0;
  return row.side === "Buy" ? quantity : -quantity;
}

export function sheetTotalsOf(rows: readonly SheetRow[], values: readonly (SheetRowValue | undefined)[]): SheetTotals {
  const totals: SheetTotals = { premium: 0, delta: 0, gamma: 0, vega: 0, theta: 0, rowsValued: 0 };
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
    totals.rowsValued += 1;
  });
  return totals;
}

export function nextStrikeRow(row: SheetRow, id: string, step: number): SheetRow {
  const strike = positiveNumberOf(row.strike);
  return { ...row, id, strike: strike === null ? row.strike : String(strike + step) };
}

export function readPricingSheet(stored: string | null): SheetRow[] {
  try {
    const parsed = JSON.parse(stored ?? "[]") as unknown;
    if (!Array.isArray(parsed)) {
      return [];
    }
    return parsed
      .filter(
        (row): row is SheetRow =>
          typeof row === "object" &&
          row !== null &&
          typeof (row as SheetRow).id === "string" &&
          typeof (row as SheetRow).underlyingSymbol === "string" &&
          typeof (row as SheetRow).expiryDate === "string" &&
          typeof (row as SheetRow).strike === "string" &&
          typeof (row as SheetRow).quantity === "string" &&
          ((row as SheetRow).right === "Call" || (row as SheetRow).right === "Put") &&
          ((row as SheetRow).side === "Buy" || (row as SheetRow).side === "Sell"),
      )
      .slice(0, mostSheetRows);
  } catch {
    return [];
  }
}

export type PricingSheetStore = {
  read: () => Promise<SheetRow[] | null>;
  save: (rows: SheetRow[]) => Promise<void>;
};

export const pricingSheetsPath = "/bff/pricing-sheets";

export const gatewayPricingSheetStore: PricingSheetStore = {
  read: async () => {
    const stored: unknown = await readFromGateway(pricingSheetsPath);
    if (!Array.isArray(stored) || stored.length === 0) {
      return null;
    }
    return readPricingSheet(JSON.stringify((stored[0] as { rows?: unknown }).rows ?? []));
  },
  save: (rows) => replaceOnGateway(pricingSheetsPath, [{ name: "desk", rows }]),
};
