// @vitest-environment jsdom
import { act, renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { chainLayoutStorageKey, defaultChainLayout, defaultWidthOf, useChainLayout } from "./chainLayout";

function storedLayout() {
  return JSON.parse(window.localStorage.getItem(chainLayoutStorageKey) ?? "null");
}

describe("the chain layout the trader arranges", () => {
  afterEach(() => {
    window.localStorage.clear();
    vi.restoreAllMocks();
  });

  it("starts from what the trader left last time and keeps every change", () => {
    window.localStorage.setItem(
      chainLayoutStorageKey,
      JSON.stringify({ shownColumnSets: ["greeks"], isSmileShown: false }),
    );
    const arranged = renderHook(() => useChainLayout());

    expect(arranged.result.current.layout.shownColumnSets).toEqual(["greeks"]);
    expect(arranged.result.current.layout.isSmileShown).toBe(false);

    act(() => arranged.result.current.toggleColumnSet("delta"));
    expect(arranged.result.current.layout.shownColumnSets).toEqual(["greeks", "delta"]);
    act(() => arranged.result.current.toggleColumnSet("greeks"));
    expect(arranged.result.current.layout.shownColumnSets).toEqual(["delta"]);
    expect(storedLayout().shownColumnSets).toEqual(["delta"]);
  });

  it("shows and hides the smile and the inspector, each on its own", () => {
    const arranged = renderHook(() => useChainLayout());

    act(() => arranged.result.current.toggleSmile());
    expect([arranged.result.current.layout.isSmileShown, arranged.result.current.layout.isInspectorShown]).toEqual([
      false,
      true,
    ]);
    act(() => arranged.result.current.toggleInspector());
    expect([arranged.result.current.layout.isSmileShown, arranged.result.current.layout.isInspectorShown]).toEqual([
      false,
      false,
    ]);
    act(() => arranged.result.current.toggleSmile());
    expect(storedLayout()).toMatchObject({ isSmileShown: true, isInspectorShown: false });
  });

  it("remembers resized columns until the trader resets them, and the chosen signal threshold", () => {
    const arranged = renderHook(() => useChainLayout());

    act(() => arranged.result.current.recordColumnWidths({ Delta: 90 }));
    act(() => arranged.result.current.recordColumnWidths({ Gamma: 100 }));
    expect(arranged.result.current.layout.columnWidths).toEqual({ Delta: 90, Gamma: 100 });
    act(() => arranged.result.current.chooseSignalThreshold(3));
    expect(storedLayout()).toMatchObject({ columnWidths: { Delta: 90, Gamma: 100 }, signalThresholdInTicks: 3 });

    act(() => arranged.result.current.resetColumnWidths());
    expect(arranged.result.current.layout.columnWidths).toEqual({});
    expect(arranged.result.current.layout.signalThresholdInTicks).toBe(3);
  });

  it("still works when the browser refuses its storage", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("storage disabled");
    });
    const setItem = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("storage disabled");
    });

    const arranged = renderHook(() => useChainLayout());
    expect(arranged.result.current.layout).toEqual(defaultChainLayout);
    act(() => arranged.result.current.toggleSmile());

    expect(arranged.result.current.layout.isSmileShown).toBe(false);
    expect(setItem).toHaveBeenCalled();
  });
});

describe("default column widths", () => {
  it("leave room for prices, signals and greeks", () => {
    expect(
      (
        [
          "TheoreticalValue",
          "BidPrice",
          "AskPrice",
          "VersusMidInTicks",
          "BidAmount",
          "AskAmount",
          "TradeSignal",
          "Delta",
          "Gamma",
          "Vega",
          "Theta",
          "MarkImpliedVolatility",
        ] as const
      ).map(defaultWidthOf),
    ).toEqual([96, 88, 88, 58, 66, 66, 108, 74, 88, 88, 88, 68]);
  });
});
