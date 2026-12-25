// @vitest-environment jsdom
import { act, renderHook, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { twoTabs } from "../realtime/preferenceChannel.testkit";
import {
  type ChainLayout,
  type ChainLayoutStore,
  chainLayoutStorageKey,
  defaultChainLayout,
  defaultWidthOf,
  useChainLayout,
} from "./chainLayout";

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
    ).toEqual([100, 100, 100, 58, 66, 66, 108, 74, 88, 88, 88, 68]);
  });

  it("takes the layout the user saved on the gateway and saves every change there", async () => {
    const saved: ChainLayout = { ...defaultChainLayout, shownColumnSets: ["greeks"], isSmileShown: false };
    const store = {
      read: vi.fn(async () => saved),
      save: vi.fn(async (_layout: ChainLayout) => {}),
    } satisfies ChainLayoutStore;
    const { result } = renderHook(() => useChainLayout(store));

    await waitFor(() => expect(result.current.layout.shownColumnSets).toEqual(["greeks"]));
    act(() => result.current.toggleSmile());

    expect(store.save).toHaveBeenLastCalledWith({ ...saved, isSmileShown: true });
    expect(storedLayout().isSmileShown).toBe(true);
  });

  it("keeps what the user changed while the saved layout was still being read, and the rest as saved", async () => {
    window.localStorage.setItem(chainLayoutStorageKey, JSON.stringify({ shownColumnSets: ["delta"] }));
    let answer: (saved: ChainLayout) => void = () => {};
    const store = {
      read: vi.fn(() => new Promise<ChainLayout>((resolve) => (answer = resolve))),
      save: vi.fn(async (_layout: ChainLayout) => {}),
    } satisfies ChainLayoutStore;
    const { result } = renderHook(() => useChainLayout(store));
    const saved: ChainLayout = { ...defaultChainLayout, shownColumnSets: ["greeks"], isSmileShown: false };
    const chosen = !result.current.layout.isInspectorShown;

    act(() => result.current.toggleInspector());
    await act(async () => answer({ ...saved, isInspectorShown: !chosen }));
    expect(result.current.layout).toEqual({ ...saved, isInspectorShown: chosen });
    expect(store.save).toHaveBeenCalledExactlyOnceWith({ ...saved, isInspectorShown: chosen });
  });

  it("sends the browser copy to the gateway when the user has nothing saved there yet", async () => {
    window.localStorage.setItem(chainLayoutStorageKey, JSON.stringify({ shownColumnSets: ["delta"] }));
    const store = {
      read: vi.fn(async () => null),
      save: vi.fn(async (_layout: ChainLayout) => {}),
    } satisfies ChainLayoutStore;
    renderHook(() => useChainLayout(store));

    await waitFor(() => expect(store.save).toHaveBeenCalled());
    expect(store.save.mock.calls[0]?.[0].shownColumnSets).toEqual(["delta"]);
  });

  it("keeps working from the browser copy when the gateway cannot answer, without saving there", async () => {
    const store = {
      read: vi.fn(async () => Promise.reject(new Error("down"))),
      save: vi.fn(async () => {}),
    } satisfies ChainLayoutStore;
    const { result } = renderHook(() => useChainLayout(store));
    await waitFor(() => expect(store.read).toHaveBeenCalled());

    act(() => result.current.toggleInspector());

    expect(store.save).not.toHaveBeenCalled();
    expect(result.current.layout.isInspectorShown).toBe(false);
  });

  it("follows the columns arranged in another tab and ignores what is not a layout", () => {
    const [first, second] = twoTabs();
    const one = renderHook(() => useChainLayout(undefined, first));
    const other = renderHook(() => useChainLayout(undefined, second));

    act(() => one.result.current.toggleColumnSet("delta"));
    expect(other.result.current.layout.shownColumnSets).toEqual(one.result.current.layout.shownColumnSets);

    const before = other.result.current.layout;
    act(() => first.announce("chain-layout", "not a layout"));
    act(() => first.announce("chain-layout", null));
    expect(other.result.current.layout).toBe(before);
  });
});
