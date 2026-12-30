import type { ColDef, ColGroupDef } from "ag-grid-community";

const figureCharacterWidthInPixels = 7.5;
const figureCellPaddingInPixels = 20;
const widthStepInPixels = 8;

type FigureColumn<Row> = {
  colId: string;
  valueOf: (row: Row) => unknown;
  textOf: (value: unknown, row: Row) => string;
};

export function widthForFigure(text: string): number {
  const exact = text.length * figureCharacterWidthInPixels + figureCellPaddingInPixels;
  return Math.ceil(exact / widthStepInPixels) * widthStepInPixels;
}

function longestFigureOf<Row>(rows: readonly Row[], column: FigureColumn<Row>): string | null {
  let longest: string | null = null;
  for (const row of rows) {
    const value = column.valueOf(row);
    if (typeof value === "number" && Number.isFinite(value)) {
      const text = column.textOf(value, row);
      if (longest === null || text.length > longest.length) {
        longest = text;
      }
    }
  }
  return longest;
}

export function widestFiguresOf<Row>(
  rows: readonly Row[],
  columns: readonly FigureColumn<Row>[],
): Record<string, number> {
  const widths: Record<string, number> = {};
  for (const column of columns) {
    const longest = longestFigureOf(rows, column);
    if (longest !== null) {
      widths[column.colId] = widthForFigure(longest);
    }
  }
  return widths;
}

export type HeldWidths = { chain: string; widths: Readonly<Record<string, number>> };

export function widthsThatOnlyGrow(
  held: HeldWidths | null,
  chain: string,
  measured: Readonly<Record<string, number>>,
): HeldWidths {
  if (held?.chain !== chain) {
    return { chain, widths: measured };
  }
  const grown = Object.entries(measured).filter(([column, width]) => width > (held.widths[column] ?? 0));
  return grown.length === 0 ? held : { chain, widths: { ...held.widths, ...Object.fromEntries(grown) } };
}

type AnyColumn<Row> = ColDef<Row> | ColGroupDef<Row>;

const isGroup = <Row>(column: AnyColumn<Row>): column is ColGroupDef<Row> => "children" in column;

function leavesOf<Row>(columns: readonly AnyColumn<Row>[]): ColDef<Row>[] {
  return columns.flatMap((column) => (isGroup(column) ? leavesOf(column.children) : [column]));
}

export function figureColumnsOf<Row>(columns: readonly AnyColumn<Row>[]): FigureColumn<Row>[] {
  return leavesOf(columns).flatMap((column): FigureColumn<Row>[] => {
    const { colId, valueGetter, valueFormatter } = column;
    if (
      column.type !== "rightAligned" ||
      colId === undefined ||
      typeof valueGetter !== "function" ||
      typeof valueFormatter !== "function"
    ) {
      return [];
    }
    return [
      {
        colId,
        valueOf: (row) => valueGetter({ data: row } as Parameters<typeof valueGetter>[0]),
        textOf: (value, row) => valueFormatter({ value, data: row } as Parameters<typeof valueFormatter>[0]),
      },
    ];
  });
}

export function withFigureWidths<Row>(
  columns: readonly AnyColumn<Row>[],
  figureWidths: Readonly<Record<string, number>>,
): AnyColumn<Row>[] {
  return columns.map((column) => {
    if (isGroup(column)) {
      return { ...column, children: withFigureWidths(column.children, figureWidths) };
    }
    const figureWidth = column.colId === undefined ? undefined : figureWidths[column.colId];
    if (figureWidth === undefined || figureWidth <= (column.minWidth ?? 0)) {
      return column;
    }
    return { ...column, minWidth: figureWidth, width: Math.max(column.width ?? 0, figureWidth) };
  });
}
