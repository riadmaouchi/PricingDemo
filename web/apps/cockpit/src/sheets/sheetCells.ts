import type { DeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { mostCharactersPerCell, type SheetRow } from "./pricingSheet";

export const typedCells = [
  "underlyingSymbol",
  "expiryDate",
  "strike",
  "right",
  "side",
  "quantity",
  "volatility",
] as const;

export type TypedCell = (typeof typedCells)[number];

const twoDigits = (text: string) => text.padStart(2, "0");

export function expiryTyped(text: string, language: DeskLanguage): string {
  const typed = text.trim();
  const parts = /^(\d{1,2})[/.-](\d{1,2})[/.-](\d{4})$/.exec(typed);
  if (!parts) {
    return typed;
  }
  const [, first = "", second = "", year] = parts;
  const [day, month] = language === "fr" ? [first, second] : [second, first];
  return `${year}-${twoDigits(month)}-${twoDigits(day)}`;
}

function choiceTyped<Choice extends string>(
  text: string,
  current: Choice,
  choices: readonly (readonly [string, Choice])[],
): Choice {
  const typed = text.trim().toLowerCase();
  return typed === "" ? current : (choices.find(([word]) => word.startsWith(typed))?.[1] ?? current);
}

const rightWords = [
  ["call", "Call"],
  ["put", "Put"],
] as const;

const sideWords = [
  ["buy", "Buy"],
  ["achat", "Buy"],
  ["sell", "Sell"],
  ["vente", "Sell"],
] as const;

export function rowWithCellTyped(row: SheetRow, cell: TypedCell, text: string, language: DeskLanguage): SheetRow {
  const typed = text.trim().slice(0, mostCharactersPerCell);
  switch (cell) {
    case "underlyingSymbol":
      return { ...row, underlyingSymbol: typed.toUpperCase() };
    case "expiryDate":
      return { ...row, expiryDate: expiryTyped(typed, language) };
    case "right":
      return { ...row, right: choiceTyped(typed, row.right, rightWords) };
    case "side":
      return { ...row, side: choiceTyped(typed, row.side, sideWords) };
    case "volatility":
      return { ...row, volatility: amountTyped(withoutPercentSign(typed), language) };
    default:
      return { ...row, [cell]: amountTyped(typed, language) };
  }
}

function withoutPercentSign(typed: string): string {
  return typed.endsWith("%") ? typed.slice(0, -1).trimEnd() : typed;
}

function amountTyped(typed: string, language: DeskLanguage): string {
  return amountToWire(typed, language) ?? typed;
}

export function rowWithCellCleared(row: SheetRow, cell: TypedCell): SheetRow {
  return cell === "right" || cell === "side" ? row : { ...row, [cell]: "" };
}

export function editableTextOf(row: SheetRow, cell: TypedCell, language: DeskLanguage): string {
  const isAmount = cell === "strike" || cell === "quantity" || cell === "volatility";
  return isAmount && language === "fr" ? row[cell].replace(".", ",") : row[cell];
}

export function copiedFigureOf(value: number | undefined, language: DeskLanguage): string {
  if (value === undefined || !Number.isFinite(value)) {
    return "";
  }
  return language === "fr" ? String(value).replace(".", ",") : String(value);
}

export function filledDown(
  rows: readonly SheetRow[],
  selection: { firstRow: number; lastRow: number; cells: readonly TypedCell[] },
): SheetRow[] {
  const isOneRow = selection.firstRow === selection.lastRow;
  const source = rows[isOneRow ? selection.firstRow - 1 : selection.firstRow];
  if (!source) {
    return [...rows];
  }
  const copied = Object.fromEntries(selection.cells.map((cell) => [cell, source[cell]]));
  const firstFilled = isOneRow ? selection.firstRow : selection.firstRow + 1;
  return rows.map((row, index) => (index >= firstFilled && index <= selection.lastRow ? { ...row, ...copied } : row));
}
