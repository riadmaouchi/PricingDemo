import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";
import { CloudOffIcon } from "lucide-react";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import {
  emptySheetRow,
  gatewayPricingSheetStore,
  isBlank,
  isComplete,
  mostSheetRows,
  type PricingSheetStore,
  pricingSheetStorageKey,
  readPricingSheet,
  type SheetRow,
  type SheetRowValue,
  sheetTotalsOf,
  wireRowOf,
} from "./pricingSheet";

addCockpitViewMessages();

const refreshIntervalInMilliseconds = 1_000;

export async function valueSheetRows(rows: Wire.PricingSheetRowMessage[]): Promise<SheetRowValue[]> {
  return invokeOnOptionChainHub(await optionChainConnection.connected(), "ValueSheetRows", rows);
}

function savedRows(): SheetRow[] {
  try {
    return readPricingSheet(window.localStorage.getItem(pricingSheetStorageKey));
  } catch {
    return [];
  }
}

function saveRows(rows: readonly SheetRow[]) {
  try {
    window.localStorage.setItem(pricingSheetStorageKey, JSON.stringify(rows.filter((row) => !isBlank(row))));
  } catch {
    return;
  }
}

function withTrailingBlankRow(rows: readonly SheetRow[], newId: () => string): SheetRow[] {
  const last = rows.at(-1);
  return last && isBlank(last) ? [...rows] : [...rows, emptySheetRow(newId(), last)];
}

function useSheetValues(rows: readonly SheetRow[], valueRows: typeof valueSheetRows) {
  const complete = rows.filter(isComplete);
  const wireRows = complete.map(wireRowOf);
  const values = useQuery({
    queryKey: ["pricing-sheet-values", wireRows],
    queryFn: () => valueRows(wireRows),
    enabled: wireRows.length > 0,
    refetchInterval: refreshIntervalInMilliseconds,
  });
  return rows.map((row) => {
    const index = complete.indexOf(row);
    return index >= 0 ? values.data?.[index] : undefined;
  });
}

const newRowId = () => crypto.randomUUID();

const knownSources = ["Listed", "Unlisted", "Unavailable"] as const;

const knownRefusals = [
  "InvalidTerms",
  "NoSurface",
  "NoSpot",
  "BeyondTheListedExpiries",
  "SurfaceOutsideTheSpreads",
] as const;

function sourceOf(source: string): (typeof knownSources)[number] {
  return knownSources.find((known) => known === source) ?? "Unavailable";
}

function refusalOf(refusal: string): (typeof knownRefusals)[number] | "other" {
  return knownRefusals.find((known) => known === refusal) ?? "other";
}

const defaultSaveDelayInMilliseconds = 500;

export function PricingSheetView({
  valueRows = valueSheetRows,
  store = gatewayPricingSheetStore,
  saveDelayInMilliseconds = defaultSaveDelayInMilliseconds,
}: Readonly<{ valueRows?: typeof valueSheetRows; store?: PricingSheetStore; saveDelayInMilliseconds?: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [rows, setRows] = useState(() => withTrailingBlankRow(savedRows(), newRowId));
  const values = useSheetValues(rows, valueRows);
  const totals = sheetTotalsOf(rows, values);
  const [isRead, setIsRead] = useState(false);
  const [unreachable, setUnreachable] = useState<"read" | "save" | null>(null);
  useEffect(() => {
    let isCurrent = true;
    store
      .read()
      .then((saved) => {
        if (isCurrent && saved) {
          setRows(withTrailingBlankRow(saved, newRowId));
        }
      })
      .catch(() => {
        if (isCurrent) {
          setUnreachable("read");
        }
      })
      .finally(() => {
        if (isCurrent) {
          setIsRead(true);
        }
      });
    return () => {
      isCurrent = false;
    };
  }, [store]);
  useEffect(() => {
    saveRows(rows);
    if (!isRead) {
      return;
    }
    const pending = setTimeout(() => {
      store
        .save(rows.filter((row) => !isBlank(row)))
        .then(() => setUnreachable(null))
        .catch(() => setUnreachable("save"));
    }, saveDelayInMilliseconds);
    return () => clearTimeout(pending);
  }, [rows, isRead, store, saveDelayInMilliseconds]);

  const change = (id: string, patch: Partial<SheetRow>) =>
    setRows((held) =>
      withTrailingBlankRow(
        held.map((row) => (row.id === id ? { ...row, ...patch } : row)),
        newRowId,
      ).slice(0, mostSheetRows),
    );
  const remove = (id: string) =>
    setRows((held) =>
      withTrailingBlankRow(
        held.filter((row) => row.id !== id),
        newRowId,
      ),
    );
  const duplicate = (id: string) =>
    setRows((held) => {
      const index = held.findIndex((row) => row.id === id);
      const source = held[index];
      if (!source || held.length >= mostSheetRows) {
        return held;
      }
      return withTrailingBlankRow(
        [...held.slice(0, index + 1), { ...source, id: newRowId() }, ...held.slice(index + 1)],
        newRowId,
      );
    });

  const amount = (value: number | undefined) =>
    value !== undefined && Number.isFinite(value) ? formatters.price.format(value) : "—";
  const greek = (value: number | undefined) =>
    value !== undefined && Number.isFinite(value) ? formatters.greek.format(value) : "—";

  return (
    <section className="pricing-sheet" aria-label={t("sheets.title")}>
      <header className="pricing-sheet-header">
        <h2 className="panel-title" title={t("sheets.hint")}>
          {t("sheets.title")}
        </h2>
      </header>
      {unreachable !== null && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t(unreachable === "read" ? "sheets.unread" : "sheets.unsaved")}
          hint={t("sheets.keptHere")}
        />
      )}
      <table className="pricing-sheet-table">
        <caption className="sr-only">{t("sheets.title")}</caption>
        <thead>
          <tr>
            {(
              [
                "underlying",
                "expiry",
                "strike",
                "right",
                "side",
                "quantity",
                "source",
                "deskFair",
                "theoretical",
                "bid",
                "ask",
                "delta",
                "vega",
                "theta",
              ] as const
            ).map((column) => (
              <th key={column} scope="col">
                {t(`sheets.columns.${column}`)}
              </th>
            ))}
            <th scope="col">
              <span className="sr-only">{t("sheets.columns.actions")}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => {
            const value = values[index];
            const blank = isBlank(row);
            const label = (column: string) =>
              t("sheets.cell", { column: t(`sheets.columns.${column}`), row: index + 1 });
            return (
              <tr key={row.id} className={blank ? "pricing-sheet-row pricing-sheet-row--new" : "pricing-sheet-row"}>
                <td>
                  <input
                    aria-label={label("underlying")}
                    value={row.underlyingSymbol}
                    onChange={(event) => change(row.id, { underlyingSymbol: event.target.value.toUpperCase() })}
                  />
                </td>
                <td>
                  <input
                    type="date"
                    aria-label={label("expiry")}
                    value={row.expiryDate}
                    onChange={(event) => change(row.id, { expiryDate: event.target.value })}
                  />
                </td>
                <td>
                  <input
                    inputMode="decimal"
                    aria-label={label("strike")}
                    value={row.strike}
                    onChange={(event) => change(row.id, { strike: event.target.value })}
                  />
                </td>
                <td>
                  <select
                    aria-label={label("right")}
                    value={row.right}
                    onChange={(event) => change(row.id, { right: event.target.value === "Put" ? "Put" : "Call" })}
                  >
                    <option value="Call">{t("sheets.call")}</option>
                    <option value="Put">{t("sheets.put")}</option>
                  </select>
                </td>
                <td>
                  <select
                    aria-label={label("side")}
                    value={row.side}
                    onChange={(event) => change(row.id, { side: event.target.value === "Sell" ? "Sell" : "Buy" })}
                  >
                    <option value="Buy">{t("sheets.buy")}</option>
                    <option value="Sell">{t("sheets.sell")}</option>
                  </select>
                </td>
                <td>
                  <input
                    inputMode="decimal"
                    aria-label={label("quantity")}
                    value={row.quantity}
                    onChange={(event) => change(row.id, { quantity: event.target.value })}
                  />
                </td>
                <td>
                  {value ? (
                    <span
                      className={`pricing-sheet-source pricing-sheet-source--${sourceOf(value.Source).toLowerCase()}`}
                      title={value.Refusal ? t(`sheets.refusals.${refusalOf(value.Refusal)}`) : undefined}
                    >
                      {t(`sheets.sources.${sourceOf(value.Source)}`)}
                    </span>
                  ) : null}
                </td>
                <td>{amount(value?.DeskFairValue)}</td>
                <td>{amount(value?.TheoreticalValue)}</td>
                <td>{amount(value?.BidPrice)}</td>
                <td>{amount(value?.AskPrice)}</td>
                <td>{greek(value?.Delta)}</td>
                <td>{amount(value?.Vega)}</td>
                <td>{amount(value?.Theta)}</td>
                <td>
                  {index < rows.length - 1 && (
                    <>
                      <button type="button" className="pricing-sheet-action" onClick={() => duplicate(row.id)}>
                        {t("sheets.duplicate")}
                      </button>
                      <button type="button" className="pricing-sheet-action" onClick={() => remove(row.id)}>
                        {t("sheets.remove")}
                      </button>
                    </>
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
        <tfoot>
          <tr className="pricing-sheet-totals">
            <th scope="row" colSpan={7}>
              {t("sheets.totals", { count: totals.rowsValued })}
            </th>
            <td>{amount(totals.premium)}</td>
            <td colSpan={3} />
            <td>{greek(totals.delta)}</td>
            <td>{amount(totals.vega)}</td>
            <td>{amount(totals.theta)}</td>
            <td />
          </tr>
        </tfoot>
      </table>
    </section>
  );
}
