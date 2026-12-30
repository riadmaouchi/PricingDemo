import type {
  CellClassParams,
  ColDef,
  ColGroupDef,
  ColumnResizedEvent,
  GridSizeChangedEvent,
  ICellRendererParams,
  RowClassParams,
  RowClassRules,
  ValueFormatterParams,
} from "ag-grid-community";
import { AgGridReact } from "ag-grid-react";
import type { TFunction } from "i18next";
import { type ReactNode, useCallback, useEffect, useMemo, useRef } from "react";
import { useTranslation } from "react-i18next";
import { type DeskFormatters, useDeskFormatters } from "../i18n/deskLanguage";
import { addQuoteMessages } from "../i18n/quoteMessages";
import { registerDeskGridModules } from "../shell/gridModules";
import { deskGridTheme } from "../shell/gridTheme";
import { ChainSideHeader } from "./ChainSideHeader";
import type { ChosenOption } from "./chainFocus";
import { ChainGridToolsContext } from "./chainGridTools";
import {
  type ChainColumn,
  callSideColumns,
  columnFamiliesOf,
  defaultWidthOf,
  isKeptWhenCollapsed,
  type OptionalColumnSet,
  putSideColumns,
} from "./chainLayout";
import { forwardShownAgainst, shownPriceDecimalsOf } from "./chainPrecision";
import { isCrossedMarket } from "./crossedMarkets";
import {
  figureColumnsOf,
  type HeldWidths,
  widestFiguresOf,
  widthsThatOnlyGrow,
  withFigureWidths,
} from "./figureWidths";
import { strikeBelowTheForwardLine } from "./forwardLine";
import { bestEdgeOf, isOutOfTheMoney, isSignal, marketPositionOf, type TradeSignal } from "./marketPosition";
import type { StrikeRow } from "./strikeRows";
import type { OptionMeasure } from "./traderBoard";

addQuoteMessages();

registerDeskGridModules();

export type ChainSide = "call" | "put";
type Measure = OptionMeasure;

const strikeColumnWidth = 100;
const narrowestFigureWidth = 72;
const chainDefaultColumn: ColDef<StrikeRow> = { sortable: false, resizable: true, suppressMovable: true };
const volatilityMeasures = new Set<Measure>([
  "BidImpliedVolatility",
  "MidImpliedVolatility",
  "AskImpliedVolatility",
  "MarkImpliedVolatility",
  "DeskVolatility",
]);

function isOffMarket(values: StrikeRow["call"]): boolean {
  if (!values || Number.isNaN(values.TheoreticalValue)) {
    return false;
  }
  return (
    (values.BidPrice > 0 && values.TheoreticalValue < values.BidPrice) ||
    (values.AskPrice > 0 && values.TheoreticalValue > values.AskPrice)
  );
}

function isInTheMoney(side: ChainSide, params: CellClassParams<StrikeRow>): boolean {
  const moneyness = params.data?.moneyness;
  return side === "call" ? moneyness === "in-the-money-call" : moneyness === "in-the-money-put";
}

export function sameDisplayedNumber(left: number | null | undefined, right: number | null | undefined): boolean {
  return left === right || (Number.isNaN(left) && Number.isNaN(right));
}

function formatWith(formatter: Intl.NumberFormat) {
  return (params: ValueFormatterParams<StrikeRow, number>) =>
    params.value == null || Number.isNaN(params.value) ? "" : formatter.format(params.value);
}

type RequestQuoteCellProps = ICellRendererParams<StrikeRow> & {
  side: ChainSide;
  label: (strike: number) => string;
  onRequestQuote: (strike: number, side: ChainSide) => void;
};

function RequestQuoteCell({ data, side, label, onRequestQuote }: RequestQuoteCellProps) {
  if (!data || !(side === "call" ? data.callOptionId : data.putOptionId)) {
    return null;
  }
  return (
    <button
      type="button"
      className="rfs-cell"
      aria-label={label(data.strike)}
      onClick={() => onRequestQuote(data.strike, side)}
    >
      RFS
    </button>
  );
}

const requestQuoteColumnWidth = 52;

const flashedMeasures: ReadonlySet<Measure> = new Set(["BidPrice", "AskPrice", "TheoreticalValue"]);

export interface ChainColumnOptions {
  isNarrow?: boolean;
  shownColumnSets?: readonly OptionalColumnSet[] | undefined;
  columnWidths?: Readonly<Record<string, number>> | undefined;
  signalThresholdInTicks?: number | undefined;
  isMarketReliable?: boolean | undefined;
  forward?: number | undefined;
  onRequestQuote?: ((strike: number, side: ChainSide) => void) | null | undefined;
}

export function chainColumns(
  t: TFunction,
  formatters: DeskFormatters,
  {
    shownColumnSets = ["impliedVolatilities", "ticks", "delta"],
    columnWidths = {},
    signalThresholdInTicks = 2,
    isMarketReliable = true,
    forward = Number.NaN,
    onRequestQuote = null,
    isNarrow = false,
  }: ChainColumnOptions = {},
): (ColDef<StrikeRow> | ColGroupDef<StrikeRow>)[] {
  const widthOf = (side: ChainSide, column: ChainColumn) => columnWidths[`${side}-${column}`] ?? defaultWidthOf(column);
  const formatStrike = formatWith(formatters.strike);
  const priceFormatters = new Map<number, Intl.NumberFormat>();
  const priceFormatterOf = (decimals: number) => {
    let formatter = priceFormatters.get(decimals);
    if (formatter === undefined) {
      formatter = new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
        minimumFractionDigits: decimals,
        maximumFractionDigits: decimals,
      });
      priceFormatters.set(decimals, formatter);
    }
    return formatter;
  };
  const formatPriceOn = (side: ChainSide) => (params: ValueFormatterParams<StrikeRow, number>) =>
    params.value == null || Number.isNaN(params.value)
      ? ""
      : priceFormatterOf(shownPriceDecimalsOf(params.value, params.data?.[side]?.TickSize)).format(params.value);
  const formatGreek = formatWith(formatters.greek);
  const formatGamma = formatWith(formatters.gamma);
  const formatAmount = formatWith(formatters.amount);
  const formatVolatility = formatWith(formatters.volatility);
  const formatterOf = (measure: Measure) => {
    if (volatilityMeasures.has(measure)) {
      return formatVolatility;
    }
    if (measure === "BidAmount" || measure === "AskAmount") {
      return formatAmount;
    }
    if (measure === "Gamma") {
      return formatGamma;
    }
    return measure === "Delta" ? formatGreek : null;
  };
  const measureColumn = (side: ChainSide, measure: Measure): ColDef<StrikeRow> => {
    const isTheoreticalValue = measure === "TheoreticalValue";
    return {
      headerName: t(`measures.${measure}`),
      colId: `${side}-${measure}`,
      valueGetter: (params) => params.data?.[side]?.[measure],
      equals: sameDisplayedNumber,
      valueFormatter: formatterOf(measure) ?? formatPriceOn(side),
      enableCellChangeFlash: flashedMeasures.has(measure),
      type: "rightAligned",
      width: widthOf(side, measure),
      minWidth: isNarrow ? Math.min(narrowestFigureWidth, defaultWidthOf(measure)) : defaultWidthOf(measure),
      cellClassRules: {
        "cell-in-the-money": (params) => isInTheMoney(side, params),
        "cell-theoretical-value": () => isTheoreticalValue,
        "cell-off-market": (params) => isTheoreticalValue && isOffMarket(params.data?.[side] ?? null),
        "cell-crossed": (params) =>
          (measure === "BidPrice" || measure === "AskPrice") && isCrossedMarket(params.data?.[side] ?? null),
        "cell-bid": () => measure === "BidPrice",
        "cell-ask": () => measure === "AskPrice",
        "cell-amount": () => measure === "BidAmount" || measure === "AskAmount",
        "cell-volatility": () => volatilityMeasures.has(measure),
      },
    };
  };
  const formatTicks = formatWith(
    new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
      maximumFractionDigits: 1,
      signDisplay: "exceptZero",
    }),
  );
  const ticksColumn = (side: ChainSide): ColDef<StrikeRow> => ({
    headerName: t("measures.VersusMidInTicks"),
    colId: `${side}-VersusMidInTicks`,
    valueGetter: (params) => marketPositionOf(params.data?.[side] ?? null, Number.NaN)?.versusMidInTicks,
    equals: sameDisplayedNumber,
    valueFormatter: formatTicks,
    type: "rightAligned",
    width: widthOf(side, "VersusMidInTicks"),
    minWidth: defaultWidthOf("VersusMidInTicks"),
    cellClassRules: {
      "cell-above-market": (params) => (params.value ?? 0) > 0,
      "cell-below-market": (params) => (params.value ?? 0) < 0,
    },
  });
  const formatSignedEdge = new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
    maximumFractionDigits: 1,
    signDisplay: "always",
  });
  const describeEdge = (edge: TradeSignal | null | undefined) => {
    if (!edge) {
      return "";
    }
    const arrow = edge.action === "buy" ? "▲" : "▼";
    const action = t(`signal.${edge.action}`);
    return `${arrow} ${action} ${formatSignedEdge.format(edge.edgeInTicks)}`;
  };
  const signalColumn = (side: ChainSide): ColDef<StrikeRow> => ({
    headerName: t("signal.column"),
    headerTooltip: t("signal.columnHelp"),
    colId: `${side}-TradeSignal`,
    valueGetter: (params) =>
      params.data && isOutOfTheMoney(params.data.strike, side, forward)
        ? bestEdgeOf(params.data[side], isMarketReliable)
        : null,
    valueFormatter: (params) => describeEdge(params.value as TradeSignal | null),
    equals: (left, right) => describeEdge(left as TradeSignal | null) === describeEdge(right as TradeSignal | null),
    width: widthOf(side, "TradeSignal"),
    minWidth: defaultWidthOf("TradeSignal"),
    cellClassRules: {
      "cell-signal-buy": (params) => {
        const edge = params.value as TradeSignal | null;
        return edge !== null && isSignal(edge, signalThresholdInTicks) && edge.action === "buy";
      },
      "cell-signal-sell": (params) => {
        const edge = params.value as TradeSignal | null;
        return edge !== null && isSignal(edge, signalThresholdInTicks) && edge.action === "sell";
      },
      "cell-edge-near": (params) => {
        const edge = params.value as TradeSignal | null;
        return edge !== null && !isSignal(edge, signalThresholdInTicks) && edge.edgeInTicks > -2;
      },
      "cell-edge-far": (params) => {
        const edge = params.value as TradeSignal | null;
        return edge !== null && !isSignal(edge, signalThresholdInTicks) && edge.edgeInTicks <= -2;
      },
    },
  });
  const columnOf = (side: ChainSide, column: ChainColumn): ColDef<StrikeRow> => {
    if (column === "VersusMidInTicks") {
      return ticksColumn(side);
    }
    return column === "TradeSignal" ? signalColumn(side) : measureColumn(side, column);
  };
  const requestQuoteColumn = (side: ChainSide): ColDef<StrikeRow>[] =>
    onRequestQuote === null
      ? []
      : [
          {
            headerName: t("quotes.rfs"),
            colId: `${side}-RequestQuote`,
            cellRenderer: RequestQuoteCell,
            cellRendererParams: {
              side,
              onRequestQuote,
              label: (strike: number) =>
                t("quotes.requestInGrid", {
                  right: side === "call" ? t("inspector.call") : t("inspector.put"),
                  strike: formatters.strike.format(strike),
                }),
            },
            width: requestQuoteColumnWidth,
            minWidth: requestQuoteColumnWidth,
            maxWidth: requestQuoteColumnWidth,
            resizable: false,
            sortable: false,
            cellClass: "cell-request-quote",
          },
        ];
  const familyGroupsOf = (side: ChainSide, columns: readonly ChainColumn[]): ColGroupDef<StrikeRow>[] =>
    columnFamiliesOf(columns).map(({ family, columns: familyColumns }) => ({
      headerName: t(`grid.families.${family}`),
      groupId: `${side}-${family}`,
      headerClass: `header-family header-family--${family}`,
      openByDefault: true,
      children: familyColumns.map((column) => ({
        ...columnOf(side, column),
        ...(isKeptWhenCollapsed(column) ? {} : { columnGroupShow: "open" as const }),
      })),
    }));
  return [
    {
      headerName: t("grid.calls"),
      headerClass: "header-calls",
      headerGroupComponent: ChainSideHeader,
      children: [...familyGroupsOf("call", callSideColumns(shownColumnSets)), ...requestQuoteColumn("call")],
    },
    {
      headerName: t("grid.strike"),
      field: "strike",
      valueFormatter: formatStrike,
      cellClass: "cell-strike",
      headerClass: "header-strike",
      width: columnWidths.strike ?? strikeColumnWidth,
      minWidth: isNarrow ? narrowestFigureWidth : strikeColumnWidth,
    },
    {
      headerName: t("grid.puts"),
      headerClass: "header-puts",
      children: [...requestQuoteColumn("put"), ...familyGroupsOf("put", putSideColumns(shownColumnSets))],
    },
  ];
}

type ChainGridProps = {
  rows: StrikeRow[];
  selectedStrike: number | null;
  onSelectStrike: (strike: number) => void;
  shownColumnSets?: readonly OptionalColumnSet[];
  columnWidths?: Readonly<Record<string, number>>;
  onColumnWidthsChosen?: (widths: Record<string, number>) => void;
  signalThresholdInTicks?: number;
  isMarketReliable?: boolean;
  forward?: number;
  onRequestQuote?: (strike: number, side: ChainSide) => void;
  tools?: ReactNode;
  isNarrow?: boolean;
  chosenOptions?: readonly ChosenOption[];
  onChooseOption?: (option: ChosenOption) => void;
};

const chainGroupHeaderHeight = 24;
const chainGridTheme = deskGridTheme.withParams({ headerHeight: 26 });

const noColumnWidths: Readonly<Record<string, number>> = {};
const noChosenOption: readonly ChosenOption[] = [];
const defaultColumnSets: readonly OptionalColumnSet[] = ["impliedVolatilities", "ticks", "delta"];

export default function ChainGrid({
  rows,
  selectedStrike,
  onSelectStrike,
  shownColumnSets = defaultColumnSets,
  columnWidths = noColumnWidths,
  onColumnWidthsChosen,
  signalThresholdInTicks = 2,
  isMarketReliable = true,
  forward = Number.NaN,
  onRequestQuote,
  tools = null,
  isNarrow = false,
  chosenOptions = noChosenOption,
  onChooseOption,
}: Readonly<ChainGridProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const roundedForward = forwardShownAgainst(
    forward,
    rows.map((row) => row.strike),
  );
  const chosenColumnWidths = useRef(columnWidths);
  chosenColumnWidths.current = columnWidths;
  const requestQuoteRef = useRef(onRequestQuote);
  requestQuoteRef.current = onRequestQuote;
  const hasQuoteRequests = onRequestQuote !== undefined;
  const requestQuote = useCallback((strike: number, side: ChainSide) => requestQuoteRef.current?.(strike, side), []);
  const columns = useMemo(
    () =>
      chainColumns(t, formatters, {
        shownColumnSets,
        columnWidths: chosenColumnWidths.current,
        signalThresholdInTicks,
        isMarketReliable,
        forward: roundedForward,
        onRequestQuote: hasQuoteRequests ? requestQuote : null,
        isNarrow,
      }),
    [
      t,
      formatters,
      shownColumnSets,
      signalThresholdInTicks,
      isMarketReliable,
      roundedForward,
      hasQuoteRequests,
      requestQuote,
      isNarrow,
    ],
  );
  const heldWidths = useRef<HeldWidths | null>(null);
  heldWidths.current = widthsThatOnlyGrow(
    heldWidths.current,
    rows[0]?.callOptionId ?? rows[0]?.putOptionId ?? "",
    widestFiguresOf(rows, figureColumnsOf(columns)),
  );
  const figureWidths = heldWidths.current.widths;
  const shownColumns = useMemo(() => withFigureWidths(columns, figureWidths), [columns, figureWidths]);
  const gridApi = useRef<GridSizeChangedEvent<StrikeRow>["api"] | null>(null);
  const resetWidths = Object.keys(columnWidths).length === 0;
  useEffect(() => {
    if (shownColumns.length > 0 && resetWidths && gridApi.current && !gridApi.current.isDestroyed()) {
      gridApi.current.sizeColumnsToFit();
    }
  }, [resetWidths, shownColumns]);
  const chosenKey = chosenOptions.map(chosenKeyOf).join(",");
  const chosenOptionsRef = useRef(chosenOptions);
  chosenOptionsRef.current = chosenOptions;
  const forwardLineStrike = strikeBelowTheForwardLine(
    rows.map((row) => row.strike),
    forward,
  );
  const rowClassRules = useMemo<RowClassRules<StrikeRow>>(() => {
    const chosen = new Set(chosenKey.split(","));
    const isChosen = (side: ChainSide) => (params: RowClassParams<StrikeRow>) =>
      params.data !== undefined && chosen.has(chosenKeyOf({ strike: params.data.strike, side }));
    return {
      "row-at-the-money": (params) => params.data?.moneyness === "at-the-money",
      "row-inspected": (params) => params.data?.strike === selectedStrike,
      "row-chosen-call": isChosen("call"),
      "row-chosen-put": isChosen("put"),
      "row-below-the-forward-line": (params) => params.data !== undefined && params.data.strike === forwardLineStrike,
    };
  }, [chosenKey, selectedStrike, forwardLineStrike]);
  const centredStrikes = useRef<string | null>(null);
  const areRowsDrawn = useRef(false);
  const rowsRef = useRef(rows);
  rowsRef.current = rows;
  const centreOnTheMoneyOncePerChain = useCallback(() => {
    const api = gridApi.current;
    const shown = rowsRef.current;
    const strikes = shown.map((row) => row.strike).join(",");
    const chosenIndex = firstChosenIndexOf(shown, chosenOptionsRef.current);
    const centredIndex = chosenIndex >= 0 ? chosenIndex : shown.findIndex((row) => row.moneyness === "at-the-money");
    if (!api || !areRowsDrawn.current || api.isDestroyed() || centredIndex < 0 || centredStrikes.current === strikes) {
      return;
    }
    centredStrikes.current = strikes;
    api.ensureIndexVisible(centredIndex, "middle");
  }, []);
  useEffect(() => {
    if (rows.length > 0) {
      centreOnTheMoneyOncePerChain();
    }
  }, [rows, centreOnTheMoneyOncePerChain]);
  const drawnChosenKey = useRef(chosenKey);
  useEffect(() => {
    if (drawnChosenKey.current === chosenKey) {
      return;
    }
    drawnChosenKey.current = chosenKey;
    const api = gridApi.current;
    if (!api || api.isDestroyed()) {
      return;
    }
    const chosenIndex = firstChosenIndexOf(rowsRef.current, chosenOptionsRef.current);
    if (areRowsDrawn.current && chosenIndex >= 0) {
      api.ensureIndexVisible(chosenIndex);
    }
  }, [chosenKey]);
  const fitToTheBoardUnlessTheTraderChoseWidths = useCallback((event: GridSizeChangedEvent<StrikeRow>) => {
    gridApi.current = event.api;
    if (Object.keys(chosenColumnWidths.current).length === 0) {
      event.api.sizeColumnsToFit();
    }
  }, []);
  const keepTheWidthsTheTraderChose = useCallback(
    (event: ColumnResizedEvent<StrikeRow>) => {
      if (!event.finished || event.source !== "uiColumnResized" || !event.columns) {
        return;
      }
      onColumnWidthsChosen?.(
        Object.fromEntries(event.api.getColumns()?.map((column) => [column.getColId(), column.getActualWidth()]) ?? []),
      );
    },
    [onColumnWidthsChosen],
  );
  return (
    <ChainGridToolsContext.Provider value={tools}>
      <AgGridReact<StrikeRow>
        theme={chainGridTheme}
        groupHeaderHeight={chainGroupHeaderHeight}
        rowData={rows}
        columnDefs={shownColumns}
        defaultColDef={chainDefaultColumn}
        getRowId={getStrikeRowId}
        rowClassRules={rowClassRules}
        onRowClicked={(event) => {
          if (event.data && !isOnAButton(event.event)) {
            onSelectStrike(event.data.strike);
          }
        }}
        onCellClicked={(event) => {
          if (event.data && onChooseOption && !isOnAButton(event.event)) {
            onChooseOption({
              strike: event.data.strike,
              side: sideOfColumn(event.column.getColId()) ?? outOfTheMoneySideAt(event.data.strike, forward),
            });
          }
        }}
        onGridReady={(event) => {
          gridApi.current = event.api;
          if (Object.keys(chosenColumnWidths.current).length === 0) {
            event.api.sizeColumnsToFit();
          }
        }}
        onFirstDataRendered={() => {
          areRowsDrawn.current = true;
          centreOnTheMoneyOncePerChain();
        }}
        onGridSizeChanged={fitToTheBoardUnlessTheTraderChoseWidths}
        onColumnResized={keepTheWidthsTheTraderChose}
        suppressCellFocus
        animateRows={false}
        cellFlashDuration={350}
        cellFadeDuration={400}
        overlayNoRowsTemplate={`<span class='grid-empty'>${t("board.noValues")}</span>`}
      />
    </ChainGridToolsContext.Provider>
  );
}

export function sideOfColumn(columnId: string): ChainSide | null {
  if (columnId.startsWith("call-")) {
    return "call";
  }
  return columnId.startsWith("put-") ? "put" : null;
}

function outOfTheMoneySideAt(strike: number, forward: number): ChainSide {
  return strike < forward ? "put" : "call";
}

function chosenKeyOf({ strike, side }: ChosenOption): string {
  return `${side}${strike}`;
}

function firstChosenIndexOf(rows: readonly StrikeRow[], chosen: readonly ChosenOption[]): number {
  return rows.findIndex((row) => chosen.some((option) => option.strike === row.strike));
}

function isOnAButton(click: Event | null | undefined): boolean {
  return click?.target instanceof Element && click.target.closest("button") !== null;
}

function getStrikeRowId(params: { data: StrikeRow }): string {
  return String(params.data.strike);
}
