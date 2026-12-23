import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import type { ColDef, IDatasource, IGetRowsParams, ValueFormatterParams } from "ag-grid-community";
import i18next from "i18next";
import type { OptionContractPage, OptionContractRow } from "./contractPageCursors";

type GridProps = {
  columnDefs: ColDef<OptionContractRow>[];
  rowModelType: string;
  datasource: IDatasource;
  cacheBlockSize: number;
  maxBlocksInCache: number;
  maxConcurrentDatasourceRequests: number;
  infiniteInitialRowCount: number;
  blockLoadDebounceMillis: number;
  getRowId: (params: { data: OptionContractRow }) => string;
  suppressCellFocus: boolean;
};

const gridProps: { latest?: GridProps } = {};
const pages = vi.hoisted(() => ({ read: vi.fn() }));

vi.mock("ag-grid-react", () => ({
  AgGridReact: (props: GridProps) => {
    gridProps.latest = props;
    return null;
  },
}));

vi.mock("@pricing/desk-kit/gateway/gatewayRequests", () => ({ readFromGateway: pages.read }));

const { default: InstrumentsGrid } = await import("./InstrumentsGrid");

function grid(): GridProps {
  if (!gridProps.latest) {
    throw new Error("the grid was not rendered");
  }
  return gridProps.latest;
}

function ruleNamed(rules: unknown, name: string): (params: { value: unknown }) => boolean {
  const rule = (rules as Record<string, ((params: { value: unknown }) => boolean) | undefined>)[name];
  if (!rule) {
    throw new Error(`no rule ${name}`);
  }
  return rule;
}

function contract(symbol: string): OptionContractRow {
  return {
    optionId: `id-${symbol}`,
    symbol,
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    right: 0,
    strike: 60_000,
  } as OptionContractRow;
}

function page(contracts: OptionContractRow[], nextPageAfterSymbol: string | null): OptionContractPage {
  return { contracts, nextPageAfterSymbol } as OptionContractPage;
}

function block(startRow: number) {
  const params = { startRow, endRow: startRow + 200, successCallback: vi.fn(), failCallback: vi.fn() };
  return { params, request: grid().datasource.getRows(params as unknown as IGetRowsParams) };
}

describe("instruments grid", () => {
  beforeEach(() => {
    pages.read.mockReset();
  });

  it("loads the referential by blocks of 200 contracts through an infinite row model", () => {
    render(<InstrumentsGrid underlyingSymbol={null} />);

    expect([
      grid().rowModelType,
      grid().cacheBlockSize,
      grid().maxBlocksInCache,
      grid().maxConcurrentDatasourceRequests,
    ]).toEqual(["infinite", 200, 25, 2]);
    expect([grid().infiniteInitialRowCount, grid().blockLoadDebounceMillis, grid().suppressCellFocus]).toEqual([
      200,
      80,
      true,
    ]);
    expect(grid().getRowId({ data: contract("BTC-25DEC26-60000-C") })).toBe("id-BTC-25DEC26-60000-C");
  });

  it("asks the first page of every underlying, then the next page after the last symbol, and knows the last row once the pages end", async () => {
    render(<InstrumentsGrid underlyingSymbol={null} />);
    const first = [contract("A"), contract("B")];
    pages.read.mockResolvedValueOnce(page(first, "B")).mockResolvedValueOnce(page([contract("C")], null));

    const firstBlock = block(0);
    await firstBlock.request;
    expect(pages.read).toHaveBeenLastCalledWith("/api/instruments/option-contracts?pageSize=200");
    expect(firstBlock.params.successCallback).toHaveBeenCalledWith(first, -1);

    const secondBlock = block(2);
    await secondBlock.request;
    expect(pages.read).toHaveBeenLastCalledWith("/api/instruments/option-contracts?pageSize=200&afterSymbol=B");
    expect(secondBlock.params.successCallback).toHaveBeenCalledWith([contract("C")], 3);
  });

  it("asks only the contracts of the chosen underlying", async () => {
    render(<InstrumentsGrid underlyingSymbol="ETH" />);
    pages.read.mockResolvedValueOnce(page([], null));

    await block(0).request;

    expect(pages.read).toHaveBeenCalledWith("/api/instruments/option-contracts?pageSize=200&underlyingSymbol=ETH");
  });

  it("gives up a block it has no cursor for without asking the gateway, and a block the gateway refuses", async () => {
    render(<InstrumentsGrid underlyingSymbol={null} />);
    const unknown = block(400);
    await unknown.request;
    expect(unknown.params.failCallback).toHaveBeenCalled();
    expect(pages.read).not.toHaveBeenCalled();

    pages.read.mockRejectedValueOnce(new Error("503"));
    const refused = block(0);
    await refused.request;
    expect(refused.params.failCallback).toHaveBeenCalled();
    expect(refused.params.successCallback).not.toHaveBeenCalled();
  });

  it("says the reference data does not answer, and reads the pages again when the trader asks", async () => {
    render(<InstrumentsGrid underlyingSymbol={null} />);
    pages.read.mockRejectedValueOnce(new Error("503"));
    await act(async () => {
      await block(0).request;
    });

    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent(i18next.t("referential.unanswered"));
    pages.read.mockResolvedValueOnce(page([contract("BTC-25DEC26-60000-C")], null));
    fireEvent.click(within(alert).getByRole("button", { name: i18next.t("referential.retry") }));

    expect(screen.queryByRole("alert")).toBeNull();
    const retried = block(0);
    await retried.request;
    expect(retried.params.successCallback).toHaveBeenCalled();
  });

  it("raises no alarm for a block it has no cursor for", async () => {
    render(<InstrumentsGrid underlyingSymbol={null} />);
    await act(async () => {
      await block(400).request;
    });

    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("starts the pages again when the trader chooses another underlying", async () => {
    const { rerender } = render(<InstrumentsGrid underlyingSymbol="BTC" />);
    const before = grid().datasource;
    rerender(<InstrumentsGrid underlyingSymbol="BTC" />);
    expect(grid().datasource).toBe(before);

    rerender(<InstrumentsGrid underlyingSymbol="ETH" />);
    await waitFor(() => expect(grid().datasource).not.toBe(before));
  });

  it("shows the symbol, the underlying, the expiry, the right and the strike, leaving an unknown value empty", () => {
    render(<InstrumentsGrid underlyingSymbol={null} />);
    const column = (field: string) =>
      grid().columnDefs.find((candidate) => candidate.field === field) as ColDef<OptionContractRow>;
    const format = (field: string, value: unknown) =>
      (column(field).valueFormatter as (params: ValueFormatterParams) => string)({ value } as ValueFormatterParams);

    expect(grid().columnDefs.map((candidate) => candidate.field)).toEqual([
      "symbol",
      "underlyingSymbol",
      "expiryDate",
      "right",
      "strike",
    ]);
    expect(column("symbol").cellClass).toBe("cell-symbol");
    expect(column("strike").type).toBe("rightAligned");
    expect(format("strike", 60_000)).toMatch(/^60\s000$/);
    expect(format("strike", null)).toBe("");
    expect(format("expiryDate", null)).toBe("");
    expect(ruleNamed(column("expiryDate").cellClassRules, "cell-expired")({ value: null })).toBe(false);
    expect([column("symbol").flex, column("underlyingSymbol").flex, column("strike").flex]).toEqual([2, 1, 1]);
    expect(grid().columnDefs.map((candidate) => candidate.headerName)).toEqual(
      [
        "referential.symbol",
        "referential.underlying",
        "referential.expiry",
        "referential.right",
        "referential.strike",
      ].map((key) => i18next.t(key)),
    );
    const rights = column("right").cellClassRules;
    expect([ruleNamed(rights, "cell-put")({ value: 0 }), ruleNamed(rights, "cell-call")({ value: 1 })]).toEqual([
      false,
      false,
    ]);
  });
});
