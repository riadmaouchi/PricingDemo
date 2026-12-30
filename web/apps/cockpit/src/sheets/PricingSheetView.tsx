import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { CalculatorIcon, CloudOffIcon, PlusIcon, Redo2Icon, Trash2Icon, Undo2Icon } from "lucide-react";
import { useCallback, useEffect, useId, useMemo, useRef, useState } from "react";
import {
  type ContextMenuComponentProps,
  createContextMenuComponent,
  type DataSheetGridRef,
  DynamicDataSheetGrid,
} from "react-datasheet-grid";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { holdKey } from "../shell/keysInUse";
import {
  emptySheetRow,
  firstSheetName,
  gatewayPricingSheetStore,
  isBlank,
  isComplete,
  mostCharactersPerCell,
  mostSheets,
  type PricingSheet,
  type PricingSheetStore,
  type SheetRow,
  sheetTotalsOf,
} from "./pricingSheet";
import { filledDown, typedCells } from "./sheetCells";
import { type RowActions, useSheetColumns, type ValuedRow } from "./sheetColumns";
import { useSheetBook } from "./useSheetBook";
import { useSheetValues, type ValueRows, valueSheetRows } from "./useSheetValues";
import "react-datasheet-grid/dist/style.css";
import "./PricingSheetView.css";

addCockpitViewMessages();

const defaultSaveDelayInMilliseconds = 500;
const rowHeight = 28;
const heightBeforeMeasure = 400;
const newRowId = () => crypto.randomUUID();
const noRows: readonly SheetRow[] = [];

function SheetMenuItem({ type }: Readonly<{ type: string }>) {
  const { t } = useTranslation();
  return <>{t(`sheets.menu.${type}`)}</>;
}

const TranslatedMenu = createContextMenuComponent((item) => <SheetMenuItem type={item.type} />);

const sheetMenuOf = (menu: ContextMenuComponentProps) => <TranslatedMenu {...menu} />;

function withoutItsValue({ value: _, ...row }: ValuedRow): SheetRow {
  return row;
}

function pasteAsPlainText(event: ClipboardEvent) {
  const pasted = event.clipboardData;
  if (!pasted?.types.includes("text/html") || !pasted.types.includes("text/plain")) {
    return;
  }
  event.preventDefault();
  event.stopImmediatePropagation();
  const plain = new DataTransfer();
  plain.setData("text/plain", pasted.getData("text/plain"));
  document.dispatchEvent(new ClipboardEvent("paste", { clipboardData: plain, cancelable: true }));
}

type PricingSheetViewProps = {
  valueRows?: ValueRows;
  store?: PricingSheetStore;
  saveDelayInMilliseconds?: number;
  isUnderTheChain?: boolean;
  rowsToAdd?: readonly SheetRow[];
  onAdded?: (() => void) | undefined;
  onCalculate: (rows: SheetRow[]) => void;
};

export function PricingSheetView({
  valueRows = valueSheetRows,
  store = gatewayPricingSheetStore,
  saveDelayInMilliseconds = defaultSaveDelayInMilliseconds,
  isUnderTheChain = false,
  rowsToAdd = noRows,
  onAdded,
  onCalculate,
}: Readonly<PricingSheetViewProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const nameField = useId();
  const book = useSheetBook(store, saveDelayInMilliseconds);
  const { sheets, index, show, change, changeRows, undo, redo, isRead } = book;
  const sheet = sheets[index] as PricingSheet;
  const { rows } = sheet;
  const { values, isRefused } = useSheetValues(rows, valueRows);
  const totals = sheetTotalsOf(rows, values);
  const complete = rows.filter(isComplete);
  const grid = useRef<DataSheetGridRef>(null);
  const [availableHeight, setAvailableHeight] = useState(heightBeforeMeasure);
  const area = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (area.current === null) {
      return;
    }
    const resize = new ResizeObserver(([entry]) => {
      if (entry && entry.contentRect.height > 0) {
        setAvailableHeight(entry.contentRect.height);
      }
    });
    resize.observe(area.current);
    return () => resize.disconnect();
  }, []);

  useEffect(() => {
    if (!isRead || rowsToAdd.length === 0) {
      return;
    }
    changeRows((held) => [...held.filter((row) => !isBlank(row)), ...rowsToAdd]);
    onAdded?.();
  }, [isRead, rowsToAdd, onAdded, changeRows]);

  const fillDown = useCallback(() => {
    const selected = grid.current?.selection;
    const active = grid.current?.activeCell;
    const range = selected ?? (active && { min: active, max: active });
    if (!range) {
      return;
    }
    const cells = typedCells.slice(range.min.col, range.max.col + 1);
    changeRows((held) => filledDown(held, { firstRow: range.min.row, lastRow: range.max.row, cells }));
  }, [changeRows]);

  useEffect(() => {
    const followKeys = (event: KeyboardEvent) => {
      if (!grid.current?.activeCell) {
        return;
      }
      if (!(event.metaKey || event.ctrlKey)) {
        holdKey(event);
        return;
      }
      if (event.altKey || event.target instanceof HTMLInputElement) {
        return;
      }
      const key = event.key.toLowerCase();
      const command = { z: event.shiftKey ? redo : undo, y: redo, d: fillDown }[key];
      if (command) {
        event.preventDefault();
        event.stopImmediatePropagation();
        command();
      }
    };
    const followPaste = (event: ClipboardEvent) => {
      if (grid.current?.activeCell && !(event.target instanceof HTMLInputElement)) {
        pasteAsPlainText(event);
      }
    };
    window.addEventListener("keydown", followKeys, true);
    document.addEventListener("paste", followPaste, true);
    return () => {
      window.removeEventListener("keydown", followKeys, true);
      document.removeEventListener("paste", followPaste, true);
    };
  }, [undo, redo, fillDown]);

  const calculate = useRef(onCalculate);
  calculate.current = onCalculate;
  const actions = useMemo<RowActions>(
    () => ({
      calculate: (row) => calculate.current([withoutItsValue(row as ValuedRow)]),
      remove: ({ id }) => changeRows((held) => held.filter((row) => row.id !== id)),
    }),
    [changeRows],
  );
  const { columns, rowActions } = useSheetColumns(formatters, language, actions);
  const nameOf = (name: string) => (name === firstSheetName ? t("sheets.sheet", { number: 1 }) : name);
  const addSheet = () => {
    change((held) => [...held, { name: t("sheets.sheet", { number: held.length + 1 }), rows: [] }]);
    show(sheets.length);
  };
  const removeSheet = () => {
    change((held) => held.filter((_, place) => place !== index));
    show(Math.max(0, index - 1));
  };
  const amount = (value: number) => (totals.rowsValued === 0 ? "—" : formatters.price.format(value));
  const greek = (format: Intl.NumberFormat, value: number) => (totals.rowsValued === 0 ? "—" : format.format(value));

  return (
    <section
      className={isUnderTheChain ? "pricing-sheet pricing-sheet--under-the-chain" : "pricing-sheet"}
      aria-label={t("sheets.title")}
    >
      <header className="pricing-sheet-header">
        <ToggleGroup
          type="single"
          value={String(index)}
          onValueChange={(place) => {
            if (place) {
              show(Number(place));
            }
          }}
          aria-label={t("sheets.tabs")}
          className="inspector-tabs pricing-sheet-tabs"
        >
          {sheets.map(({ name }, place) => (
            <ToggleGroupItem key={place} value={String(place)} className="inspector-tab">
              {nameOf(name)}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
        <Button
          size="icon-sm"
          variant="outline"
          aria-label={t("sheets.addSheet")}
          title={t("sheets.addSheet")}
          disabled={sheets.length >= mostSheets}
          onClick={addSheet}
        >
          <PlusIcon />
        </Button>
        <label htmlFor={nameField} className="sr-only">
          {t("sheets.name")}
        </label>
        <Input
          id={nameField}
          key={`${index}-${sheet.name}`}
          className="pricing-sheet-name"
          defaultValue={nameOf(sheet.name)}
          maxLength={mostCharactersPerCell}
          onKeyDown={(event) => {
            if (event.key === "Enter") {
              event.currentTarget.blur();
            }
          }}
          onBlur={(event) => {
            const name = event.target.value.trim();
            if (name !== "" && name !== nameOf(sheet.name)) {
              change((held) => held.map((kept, place) => (place === index ? { ...kept, name } : kept)));
            }
          }}
        />
        <Button
          size="icon-sm"
          variant="ghost"
          aria-label={t("sheets.removeSheet")}
          title={t("sheets.removeSheet")}
          disabled={sheets.length === 1}
          onClick={removeSheet}
        >
          <Trash2Icon />
        </Button>
        <span className="pricing-sheet-history">
          <Button
            size="icon-sm"
            variant="ghost"
            aria-label={t("sheets.undo")}
            title={t("sheets.undo")}
            disabled={!book.canUndo}
            onClick={undo}
          >
            <Undo2Icon />
          </Button>
          <Button
            size="icon-sm"
            variant="ghost"
            aria-label={t("sheets.redo")}
            title={t("sheets.redo")}
            disabled={!book.canRedo}
            onClick={redo}
          >
            <Redo2Icon />
          </Button>
        </span>
      </header>
      {book.unreachable !== null && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t(book.unreachable === "read" ? "sheets.unread" : "sheets.unsaved")}
          hint={t("sheets.keptHere")}
        />
      )}
      {isRefused && (
        <p className="quote-notice" role="alert">
          {t("sheets.notValued")}
        </p>
      )}
      <div ref={area} className="pricing-sheet-area">
        <DynamicDataSheetGrid<ValuedRow>
          key={index}
          ref={grid}
          className="pricing-sheet-grid"
          value={rows.map((row, place) => ({ ...row, value: values[place] }))}
          onChange={(changed) => changeRows(() => changed.map(withoutItsValue))}
          columns={columns}
          stickyRightColumn={rowActions}
          rowKey="id"
          height={availableHeight}
          rowHeight={rowHeight}
          headerRowHeight={rowHeight}
          addRowsComponent={false}
          createRow={() => ({ ...emptySheetRow(newRowId()), value: undefined })}
          duplicateRow={({ rowData }) => ({ ...rowData, id: newRowId() })}
          rowClassName={({ rowData }) => (isBlank(rowData) ? "pricing-sheet-row--new" : undefined)}
          contextMenuComponent={sheetMenuOf}
        />
      </div>
      <footer className="pricing-sheet-totals">
        <strong>{t("sheets.totals", { count: totals.rowsValued })}</strong>
        <dl>
          {(
            [
              ["premium", amount(totals.premium)],
              ["delta", greek(formatters.greek, totals.delta)],
              ["gamma", greek(formatters.gamma, totals.gamma)],
              ["vega", amount(totals.vega)],
              ["theta", amount(totals.theta)],
            ] as const
          ).map(([figure, text]) => (
            <div key={figure}>
              <dt>{t(`sheets.columns.${figure}`)}</dt>
              <dd>{text}</dd>
            </div>
          ))}
        </dl>
        <Button size="sm" variant="outline" disabled={complete.length === 0} onClick={() => onCalculate(complete)}>
          <CalculatorIcon /> {t("sheets.calculatePackage")}
        </Button>
      </footer>
      {!isUnderTheChain && <p className="panel-hint">{t("sheets.hint")}</p>}
    </section>
  );
}
