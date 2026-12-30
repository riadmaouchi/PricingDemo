import { deskPathOf } from "../shell/deskPaths";
import { type SheetRow, storedSheetsOf } from "./pricingSheet";

const noChain = { underlyingSymbol: "", expiryDate: "" };

export const stationPathOfAPackage = deskPathOf("station", noChain);

export const fullSheetPath = deskPathOf("sheets", noChain);

export function packageRowsIn(historyState: unknown): SheetRow[] | null {
  const carried = (historyState as { packageRows?: unknown } | null)?.packageRows;
  const rows = storedSheetsOf([{ rows: carried }])[0]?.rows ?? [];
  return rows.length === 0 ? null : rows;
}
