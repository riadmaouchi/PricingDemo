import type { DeskFormatters, DeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { CalculatorIcon, Trash2Icon } from "lucide-react";
import { useCallback, useMemo } from "react";
import { type CellProps, type Column, createTextColumn, type SimpleColumn } from "react-datasheet-grid";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { isBlank, isComplete, positiveNumberOf, type SheetRow, type SheetRowValue } from "./pricingSheet";
import { copiedFigureOf, editableTextOf, rowWithCellCleared, rowWithCellTyped, type TypedCell } from "./sheetCells";

export type ValuedRow = SheetRow & { value: SheetRowValue | undefined };

const typedText = createTextColumn<string>({
  continuousUpdates: false,
  deletedValue: "",
  parseUserInput: (text) => text,
  parsePastedValue: (text) => text,
  formatBlurredInput: (text) => text,
  formatInputOnFocus: (text) => text,
  formatForCopy: (text) => text,
});

type TypedCellData = {
  cell: TypedCell;
  labelOf: (row: number) => string;
  language: DeskLanguage;
  isWrong: (row: SheetRow) => boolean;
  whenEmpty: (row: ValuedRow) => string;
};

const TextOfTheCell = typedText.component as React.ComponentType<CellProps<string>>;

function TypedCellInput(cell: CellProps<ValuedRow, TypedCellData>) {
  const { columnData, rowData, rowIndex, setRowData, focus } = cell;
  const label = columnData.labelOf(rowIndex + 1);
  const isWrong = columnData.isWrong(rowData);
  const describe = useCallback(
    (element: HTMLDivElement | null) => {
      const input = element?.querySelector("input");
      input?.setAttribute("aria-label", label);
      input?.setAttribute("aria-invalid", String(isWrong));
    },
    [label, isWrong],
  );
  const text = editableTextOf(rowData, columnData.cell, columnData.language);
  return (
    <div ref={describe} className="sheet-cell">
      <TextOfTheCell
        {...cell}
        columnData={typedText.columnData}
        rowData={text}
        setRowData={(typed) =>
          setRowData({ ...rowData, ...rowWithCellTyped(rowData, columnData.cell, typed, columnData.language) })
        }
      />
      {text === "" && !focus && <span className="sheet-cell-default">{columnData.whenEmpty(rowData)}</span>}
    </div>
  );
}

type FigureData = { labelOf: (row: number) => string; textOf: (value: SheetRowValue) => string };

function FigureCell({ rowData, rowIndex, columnData }: CellProps<ValuedRow, FigureData>) {
  return (
    <output className="sheet-figure" aria-label={columnData.labelOf(rowIndex + 1)}>
      {rowData.value && columnData.textOf(rowData.value)}
    </output>
  );
}

const knownSources = ["Listed", "Unlisted", "Unavailable"] as const;

const knownRefusals = [
  "InvalidTerms",
  "InvalidVolatility",
  "NoSurface",
  "NoSpot",
  "BeyondTheListedExpiries",
  "SurfaceOutsideTheSpreads",
] as const;

function SourceCell({ rowData, rowIndex, columnData }: CellProps<ValuedRow, FigureData>) {
  const { t } = useTranslation();
  const { value } = rowData;
  const source = knownSources.find((known) => known === value?.Source) ?? "Unavailable";
  const refusal = knownRefusals.find((known) => known === value?.Refusal) ?? "other";
  return (
    <output
      className={`sheet-figure sheet-source sheet-source--${source.toLowerCase()}`}
      aria-label={columnData.labelOf(rowIndex + 1)}
      title={value?.Refusal ? t(`sheets.refusals.${refusal}`) : undefined}
    >
      {value && (value.Refusal ? t(`sheets.refusals.${refusal}`) : t(`sheets.sources.${source}`))}
    </output>
  );
}

export type RowActions = { calculate: (row: SheetRow) => void; remove: (row: SheetRow) => void };

function RowActionsCell({ rowData, rowIndex, columnData }: CellProps<ValuedRow, RowActions>) {
  const { t } = useTranslation();
  if (isBlank(rowData)) {
    return <span />;
  }
  const row = rowIndex + 1;
  return (
    <span className="sheet-row-actions">
      <Button
        size="icon-xs"
        variant="ghost"
        aria-label={t("sheets.calculateRow", { row })}
        title={t("sheets.calculateRow", { row })}
        disabled={!isComplete(rowData)}
        onClick={() => columnData.calculate(rowData)}
      >
        <CalculatorIcon />
      </Button>
      <Button
        size="icon-xs"
        variant="ghost"
        aria-label={t("sheets.removeRow", { row })}
        title={t("sheets.removeRow", { row })}
        onClick={() => columnData.remove(rowData)}
      >
        <Trash2Icon />
      </Button>
    </span>
  );
}

const widthOf: Record<TypedCell, number> = {
  underlyingSymbol: 88,
  expiryDate: 100,
  strike: 84,
  right: 52,
  side: 60,
  quantity: 76,
  volatility: 72,
};

const titleOf = {
  underlyingSymbol: "underlying",
  expiryDate: "expiry",
  strike: "strike",
  right: "right",
  side: "side",
  quantity: "quantity",
  volatility: "volatility",
} as const satisfies Record<TypedCell, string>;

const figures = [
  ["deskFair", "DeskFairValue"],
  ["bid", "BidPrice"],
  ["ask", "AskPrice"],
  ["theoretical", "TheoreticalValue"],
  ["delta", "Delta"],
  ["gamma", "Gamma"],
  ["vega", "Vega"],
  ["theta", "Theta"],
] as const;

const isAmountWrong = (text: string) => text !== "" && positiveNumberOf(text) === null;

const isWrongIn: Partial<Record<TypedCell, (row: SheetRow) => boolean>> = {
  expiryDate: (row) => row.expiryDate !== "" && !/^\d{4}-\d{2}-\d{2}$/.test(row.expiryDate),
  strike: (row) => isAmountWrong(row.strike),
  quantity: (row) => isAmountWrong(row.quantity),
  volatility: (row) => isAmountWrong(row.volatility),
};

export function useSheetColumns(formatters: DeskFormatters, language: DeskLanguage, actions: RowActions) {
  const { t } = useTranslation();
  return useMemo(() => {
    const labelOf = (column: string) => (row: number) =>
      t("sheets.cell", { column: t(`sheets.columns.${column}`), row });
    const figure = (format: Intl.NumberFormat, value: number) => (Number.isFinite(value) ? format.format(value) : "—");
    const typedColumn = (cell: TypedCell): Column<ValuedRow, TypedCellData> => ({
      id: cell,
      title: t(`sheets.columns.${titleOf[cell]}`),
      basis: widthOf[cell],
      minWidth: widthOf[cell],
      grow: 1,
      component: TypedCellInput,
      columnData: {
        cell,
        labelOf: labelOf(titleOf[cell]),
        language,
        isWrong: isWrongIn[cell] ?? (() => false),
        whenEmpty: ({ value }) =>
          cell === "volatility" && value && Number.isFinite(value.DeskVolatility)
            ? formatters.volatility.format(value.DeskVolatility)
            : "",
      },
      copyValue: ({ rowData }) => editableTextOf(rowData, cell, language),
      pasteValue: ({ rowData, value }) => ({ ...rowData, ...rowWithCellTyped(rowData, cell, value, language) }),
      deleteValue: ({ rowData }) => ({ ...rowData, ...rowWithCellCleared(rowData, cell) }),
      isCellEmpty: ({ rowData }) => rowData[cell] === "" || isBlank(rowData),
    });
    const figureColumn = ([name, measure]: (typeof figures)[number]): Column<ValuedRow, FigureData> => ({
      id: name,
      title: t(`sheets.columns.${name}`),
      basis: 80,
      minWidth: 80,
      grow: 1,
      disabled: true,
      component: FigureCell,
      columnData: {
        labelOf: labelOf(name),
        textOf: (value) =>
          figure(
            { delta: formatters.greek, gamma: formatters.gamma }[name as string] ?? formatters.price,
            value[measure],
          ),
      },
      copyValue: ({ rowData }) => copiedFigureOf(rowData.value?.[measure], language),
      isCellEmpty: () => true,
    });
    const source: Column<ValuedRow, FigureData> = {
      id: "source",
      title: t("sheets.columns.source"),
      basis: 84,
      minWidth: 84,
      grow: 1,
      disabled: true,
      component: SourceCell,
      columnData: { labelOf: labelOf("source"), textOf: (value) => value.Source },
      copyValue: ({ rowData }) => rowData.value?.Source ?? "",
      isCellEmpty: () => true,
    };
    const rowActions: SimpleColumn<ValuedRow, RowActions> = {
      title: <span className="sr-only">{t("sheets.columns.actions")}</span>,
      basis: 64,
      minWidth: 64,
      component: RowActionsCell,
      columnData: actions,
    };
    return {
      columns: [
        ...(["underlyingSymbol", "expiryDate", "strike", "right", "side", "quantity", "volatility"] as const).map(
          typedColumn,
        ),
        ...figures.map(figureColumn),
        source,
      ],
      rowActions,
    };
  }, [t, formatters, language, actions]);
}
