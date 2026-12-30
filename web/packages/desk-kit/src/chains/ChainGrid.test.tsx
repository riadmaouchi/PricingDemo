import { fireEvent, render, screen } from "@testing-library/react";
import type { ColDef, ColGroupDef, RowClassRules } from "ag-grid-community";
import i18next from "i18next";
import { createElement } from "react";
import { ChainSideHeader } from "./ChainSideHeader";
import { widthForFigure } from "./figureWidths";
import type { StrikeRow } from "./strikeRows";

type GridProps = {
  rowData: StrikeRow[];
  columnDefs: (ColDef<StrikeRow> | ColGroupDef<StrikeRow>)[];
  rowClassRules: RowClassRules<StrikeRow>;
  getRowId: (params: { data: StrikeRow }) => string;
  onRowClicked: (event: { data?: StrikeRow; event?: { target: unknown } }) => void;
  onCellClicked: (event: { data?: StrikeRow; event?: { target: unknown }; column: { getColId: () => string } }) => void;
  onGridReady: (event: { api: GridApiDouble }) => void;
  onFirstDataRendered: () => void;
  onGridSizeChanged: (event: { api: GridApiDouble }) => void;
  onColumnResized: (event: {
    finished: boolean;
    source: string;
    columns: unknown[] | null;
    api: GridApiDouble;
  }) => void;
  overlayNoRowsTemplate: string;
  cellFlashDuration: number;
  suppressCellFocus: boolean;
};

type GridApiDouble = {
  sizeColumnsToFit: ReturnType<typeof vi.fn>;
  ensureIndexVisible: ReturnType<typeof vi.fn>;
  isDestroyed: () => boolean;
  getColumns: () => { getColId: () => string; getActualWidth: () => number }[] | null;
};

const gridProps: { latest?: GridProps } = {};

vi.mock("ag-grid-react", () => ({
  AgGridReact: (props: GridProps) => {
    gridProps.latest = props;
    return null;
  },
}));

const { default: ChainGrid } = await import("./ChainGrid");

const inTheMoneyCall: StrikeRow = {
  strike: 55_000,
  call: null,
  put: null,
  callOptionId: "c-55",
  moneyness: "in-the-money-call",
};
const atTheMoney: StrikeRow = {
  strike: 60_000,
  call: null,
  put: null,
  callOptionId: "c-60",
  putOptionId: "p-60",
  moneyness: "at-the-money",
};
const rows: StrikeRow[] = [inTheMoneyCall, atTheMoney];

function ruleNamed<T>(rules: Record<string, T | undefined>, name: string): T {
  const rule = rules[name];
  if (!rule) {
    throw new Error(`no rule ${name}`);
  }
  return rule;
}

function apiDouble(columns: [string, number][] = []): GridApiDouble {
  return {
    sizeColumnsToFit: vi.fn(),
    ensureIndexVisible: vi.fn(),
    isDestroyed: () => false,
    getColumns: () => columns.map(([id, width]) => ({ getColId: () => id, getActualWidth: () => width })),
  };
}

const ruleOfTheGrid = (name: string) =>
  ruleNamed(grid().rowClassRules, name) as (params: { data?: StrikeRow }) => boolean;

function grid(): GridProps {
  if (!gridProps.latest) {
    throw new Error("the grid was not rendered");
  }
  return gridProps.latest;
}

type ColumnTree = ColDef<StrikeRow> & { children?: ColumnTree[] };

const leavesOf = (column: ColumnTree): ColDef<StrikeRow>[] =>
  column.children ? column.children.flatMap(leavesOf) : [column];

function leaf(colId: string): ColDef<StrikeRow> {
  const found = (grid().columnDefs as ColumnTree[]).flatMap(leavesOf).find((column) => column.colId === colId);
  if (!found) {
    throw new Error(`no column ${colId}`);
  }
  return found;
}

describe("the options in focus", () => {
  const gridWith = (chosenOptions: { strike: number; side: "call" | "put" }[], onChooseOption = vi.fn()) => (
    <ChainGrid
      rows={rows}
      selectedStrike={null}
      onSelectStrike={vi.fn()}
      forward={57_400}
      chosenOptions={chosenOptions}
      onChooseOption={onChooseOption}
    />
  );
  const isMarked = (name: string, row: StrikeRow) => ruleOfTheGrid(name)({ data: row });

  it("marks the side of each option and brings the first one into view when they change", () => {
    const { rerender } = render(gridWith([]));
    const api = apiDouble();
    grid().onGridReady({ api });
    grid().onFirstDataRendered();
    expect(api.ensureIndexVisible).toHaveBeenLastCalledWith(1, "middle");

    rerender(gridWith([{ strike: 55_000, side: "call" }]));

    expect(isMarked("row-chosen-call", inTheMoneyCall)).toBe(true);
    expect(isMarked("row-chosen-put", inTheMoneyCall)).toBe(false);
    expect(isMarked("row-chosen-call", atTheMoney)).toBe(false);
    expect(api.ensureIndexVisible).toHaveBeenLastCalledWith(0);
    const rules = grid().rowClassRules;
    rerender(gridWith([{ strike: 55_000, side: "call" }]));
    expect(grid().rowClassRules).toBe(rules);

    rerender(gridWith([]));
    expect(isMarked("row-chosen-call", inTheMoneyCall)).toBe(false);
    expect(api.ensureIndexVisible).toHaveBeenCalledTimes(2);
  });

  it("opens a chain on the option in focus rather than at the money", () => {
    render(gridWith([{ strike: 55_000, side: "put" }]));
    const api = apiDouble();
    grid().onGridReady({ api });
    grid().onFirstDataRendered();

    expect(api.ensureIndexVisible).toHaveBeenCalledExactlyOnceWith(0, "middle");
  });

  it("chooses the option of the side clicked, and the one out of the money from the strike", () => {
    const onChooseOption = vi.fn();
    render(gridWith([], onChooseOption));
    const click = (row: StrikeRow, column: string, target: unknown = null) =>
      grid().onCellClicked({ data: row, column: { getColId: () => column }, event: { target } });

    click(atTheMoney, "put-BidPrice");
    click(inTheMoneyCall, "call-Delta");
    click(inTheMoneyCall, "strike");
    click(atTheMoney, "strike");
    click(atTheMoney, "call-RequestQuote", document.createElement("button"));

    expect(onChooseOption.mock.calls.map(([option]) => option)).toEqual([
      { strike: 60_000, side: "put" },
      { strike: 55_000, side: "call" },
      { strike: 55_000, side: "put" },
      { strike: 60_000, side: "call" },
    ]);
  });
});

describe("chain grid", () => {
  it("gives the grid the rows, one id per strike and the empty message of the desk", () => {
    render(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} />);

    expect(grid().rowData).toBe(rows);
    expect(grid().getRowId({ data: atTheMoney })).toBe("60000");
    expect(grid().overlayNoRowsTemplate).toBe(`<span class='grid-empty'>${i18next.t("board.noValues")}</span>`);
    expect(grid().cellFlashDuration).toBe(350);
    expect(grid().suppressCellFocus).toBe(true);
  });

  it("selects the strike of a clicked row and ignores a click outside the rows", () => {
    const onSelectStrike = vi.fn();
    render(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={onSelectStrike} />);

    grid().onRowClicked({ data: inTheMoneyCall });
    grid().onRowClicked({});

    expect(onSelectStrike).toHaveBeenCalledTimes(1);
    expect(onSelectStrike).toHaveBeenCalledWith(55_000);
  });

  it("leaves the selection alone when the click is on a button of the row, and selects on its text", () => {
    const onSelectStrike = vi.fn();
    render(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={onSelectStrike} />);
    const cell = document.createElement("div");
    cell.innerHTML = "<button><span>RFS</span></button><i>55,000</i>";

    grid().onRowClicked({ data: inTheMoneyCall, event: { target: cell.querySelector("span") } });
    expect(onSelectStrike).not.toHaveBeenCalled();

    grid().onRowClicked({ data: inTheMoneyCall, event: { target: cell.querySelector("i") } });
    expect(onSelectStrike).toHaveBeenCalledExactlyOnceWith(55_000);
  });

  it("draws the forward line above the first strike at or above the forward, and follows it when it moves", () => {
    const { rerender } = render(
      <ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} forward={57_400} />,
    );
    const forwardLine = (params: { data?: StrikeRow }) => ruleOfTheGrid("row-below-the-forward-line")(params);

    expect(forwardLine({ data: atTheMoney })).toBe(true);
    expect(forwardLine({ data: inTheMoneyCall })).toBe(false);
    expect(forwardLine({})).toBe(false);

    rerender(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} forward={54_000} />);

    expect(forwardLine({ data: atTheMoney })).toBe(false);
    expect(forwardLine({ data: inTheMoneyCall })).toBe(false);
  });

  it("marks the row at the money and the inspected row, and follows the inspected strike", () => {
    const { rerender } = render(<ChainGrid rows={rows} selectedStrike={55_000} onSelectStrike={vi.fn()} />);
    const atTheMoneyRule = ruleOfTheGrid("row-at-the-money");
    const inspectedRule = (params: { data?: StrikeRow }) => ruleOfTheGrid("row-inspected")(params);

    expect(atTheMoneyRule({ data: atTheMoney })).toBe(true);
    expect(atTheMoneyRule({ data: inTheMoneyCall })).toBe(false);
    expect(atTheMoneyRule({})).toBe(false);
    expect(inspectedRule({ data: inTheMoneyCall })).toBe(true);
    expect(inspectedRule({ data: atTheMoney })).toBe(false);

    rerender(<ChainGrid rows={rows} selectedStrike={60_000} onSelectStrike={vi.fn()} />);
    expect(inspectedRule({ data: atTheMoney })).toBe(true);
    rerender(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} />);
    expect(inspectedRule({ data: atTheMoney })).toBe(false);
  });

  it("fits the columns to the board until the trader chooses widths", () => {
    const { rerender } = render(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} />);
    const api = apiDouble();

    grid().onGridReady({ api });
    grid().onGridSizeChanged({ api });
    expect(api.sizeColumnsToFit).toHaveBeenCalledTimes(2);

    rerender(
      <ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} columnWidths={{ "call-BidPrice": 140 }} />,
    );
    const chosen = apiDouble();
    grid().onGridReady({ api: chosen });
    grid().onGridSizeChanged({ api: chosen });
    expect(chosen.sizeColumnsToFit).not.toHaveBeenCalled();
  });

  it("fits the columns again when the shown columns change and no width was chosen, unless the grid is gone", () => {
    const { rerender } = render(
      <ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} shownColumnSets={["delta"]} />,
    );
    const api = apiDouble();
    grid().onGridReady({ api });
    api.sizeColumnsToFit.mockClear();

    rerender(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} shownColumnSets={["ticks"]} />);
    expect(api.sizeColumnsToFit).toHaveBeenCalledTimes(1);

    api.isDestroyed = () => true;
    rerender(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} shownColumnSets={["greeks"]} />);
    expect(api.sizeColumnsToFit).toHaveBeenCalledTimes(1);
  });

  it("keeps its columns while the figures get shorter and longer again, and fits them only when one needs more", () => {
    const pricedAt = (BidPrice: number): StrikeRow[] =>
      rows.map((row) => ({ ...row, call: { BidPrice } as StrikeRow["call"] }));
    const shown = (BidPrice: number) => (
      <ChainGrid rows={pricedAt(BidPrice)} selectedStrike={null} onSelectStrike={vi.fn()} />
    );
    const { rerender } = render(shown(1_234_567));
    const api = apiDouble();
    grid().onGridReady({ api });
    api.sizeColumnsToFit.mockClear();
    const columns = grid().columnDefs;

    rerender(shown(1));
    rerender(shown(1_234_567));
    expect(grid().columnDefs).toBe(columns);
    expect(api.sizeColumnsToFit).not.toHaveBeenCalled();

    rerender(shown(1_234_567_890_123));
    expect(api.sizeColumnsToFit).toHaveBeenCalledTimes(1);
  });

  it("keeps the widths the trader set by hand, and only those", () => {
    const onColumnWidthsChosen = vi.fn();
    render(
      <ChainGrid
        rows={rows}
        selectedStrike={null}
        onSelectStrike={vi.fn()}
        onColumnWidthsChosen={onColumnWidthsChosen}
      />,
    );
    const api = apiDouble([
      ["call-BidPrice", 140],
      ["strike", 110],
    ]);

    grid().onColumnResized({ finished: false, source: "uiColumnResized", columns: [{}], api });
    grid().onColumnResized({ finished: true, source: "sizeColumnsToFit", columns: [{}], api });
    grid().onColumnResized({ finished: true, source: "uiColumnResized", columns: null, api });
    expect(onColumnWidthsChosen).not.toHaveBeenCalled();

    grid().onColumnResized({ finished: true, source: "uiColumnResized", columns: [{}], api });
    expect(onColumnWidthsChosen).toHaveBeenCalledWith({ "call-BidPrice": 140, strike: 110 });
  });

  it("rounds the forward to the hundred before it decides which side signals", () => {
    render(
      <ChainGrid
        rows={rows}
        selectedStrike={null}
        onSelectStrike={vi.fn()}
        shownColumnSets={["signals"]}
        forward={59_960}
      />,
    );
    const quoted = { TheoreticalValue: 112, BidPrice: 100, AskPrice: 105, TickSize: 1, BidAmount: 1, AskAmount: 1 };
    const signals = leaf("call-TradeSignal");
    const getter = signals.valueGetter as (params: { data: StrikeRow }) => unknown;

    expect(getter({ data: { ...atTheMoney, call: quoted as unknown as StrikeRow["call"] } })).not.toBeNull();
  });

  it("asks for a price on the side of the RFS button, and shows none for an unlisted side", () => {
    const onRequestQuote = vi.fn();
    const onSelectStrike = vi.fn();
    render(
      <ChainGrid rows={rows} selectedStrike={null} onSelectStrike={onSelectStrike} onRequestQuote={onRequestQuote} />,
    );
    const request = leaf("put-RequestQuote");
    const cell = (data: StrikeRow | undefined) =>
      render(createElement(request.cellRenderer, { ...request.cellRendererParams, data }));

    cell(atTheMoney);
    fireEvent.click(screen.getByRole("button", { name: /^Demander un prix sur le Put 60\s000 · RFS$/ }));
    expect(onRequestQuote).toHaveBeenCalledWith(60_000, "put");
    expect(screen.getByRole("button", { name: /RFS$/ })).toHaveTextContent("RFS");

    cell(inTheMoneyCall);
    cell(undefined);
    expect(screen.getAllByRole("button", { name: /RFS$/ })).toHaveLength(1);
    const callRequest = leaf("call-RequestQuote");
    render(createElement(callRequest.cellRenderer, { ...callRequest.cellRendererParams, data: inTheMoneyCall }));
    expect(screen.getByRole("button", { name: /^Demander un prix sur le Call 55\s000 · RFS$/ })).toBeInTheDocument();
  });

  it("offers no request for stream when the desk cannot request prices", () => {
    render(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} />);

    expect(() => leaf("call-RequestQuote")).toThrow();
  });

  it("opens a chain centred on the money once, then leaves the scroll to the trader until the strikes change", () => {
    const { rerender } = render(<ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} />);
    const api = apiDouble();
    grid().onGridReady({ api });
    expect(api.ensureIndexVisible).not.toHaveBeenCalled();

    grid().onFirstDataRendered();
    expect(api.ensureIndexVisible).toHaveBeenCalledExactlyOnceWith(1, "middle");

    rerender(
      <ChainGrid rows={[{ ...inTheMoneyCall }, { ...atTheMoney }]} selectedStrike={null} onSelectStrike={vi.fn()} />,
    );
    expect(api.ensureIndexVisible).toHaveBeenCalledTimes(1);

    const nextExpiry: StrikeRow[] = [
      { ...inTheMoneyCall, strike: 50_000, moneyness: "in-the-money-call" },
      { ...inTheMoneyCall, strike: 52_000, moneyness: "in-the-money-call" },
      { ...atTheMoney, strike: 54_000 },
    ];
    rerender(<ChainGrid rows={nextExpiry} selectedStrike={null} onSelectStrike={vi.fn()} />);
    expect(api.ensureIndexVisible).toHaveBeenLastCalledWith(2, "middle");
    expect(api.ensureIndexVisible).toHaveBeenCalledTimes(2);
  });

  it("does not scroll a chain without a strike at the money", () => {
    render(<ChainGrid rows={[inTheMoneyCall]} selectedStrike={null} onSelectStrike={vi.fn()} />);
    const api = apiDouble();
    grid().onGridReady({ api });
    grid().onFirstDataRendered();

    expect(api.ensureIndexVisible).not.toHaveBeenCalled();
  });

  it("puts the tools of the trader in the header of the calls, never in a band of their own", () => {
    render(
      <ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} tools={<button type="button">x</button>} />,
    );
    const [calls, strike, puts] = grid().columnDefs as ColGroupDef<StrikeRow>[];

    expect(calls?.headerGroupComponent).toBe(ChainSideHeader);
    expect(strike?.headerGroupComponent).toBeUndefined();
    expect(puts?.headerGroupComponent).toBeUndefined();
  });

  it("widens a price column to its largest figure so that no figure is cut, and keeps the minimum for small ones", () => {
    const deepCall = {
      strike: 40_000,
      call: { BidPrice: 12_949.6, TickSize: 0.0001 },
      put: { BidPrice: 1.5, TickSize: 0.0001 },
      callOptionId: "c-40",
      putOptionId: "p-40",
      moneyness: "in-the-money-call",
    } as unknown as StrikeRow;
    render(<ChainGrid rows={[deepCall, atTheMoney]} selectedStrike={null} onSelectStrike={vi.fn()} />);
    const callBid = leaf("call-BidPrice");
    const putBid = leaf("put-BidPrice");
    const shown = (callBid.valueFormatter as (params: object) => string)({ value: 12_949.6, data: deepCall });

    expect(shown).toMatch(/^12\s949,6000$/);
    expect(callBid.minWidth).toBe(widthForFigure(shown));
    expect(callBid.width).toBeGreaterThanOrEqual(widthForFigure(shown));
    expect(putBid.minWidth).toBeLessThan(widthForFigure(shown));
  });
});
