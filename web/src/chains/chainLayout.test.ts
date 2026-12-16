import {
  callSideColumns,
  columnSetsOfferedTo,
  defaultChainLayout,
  optionalColumnSets,
  putSideColumns,
  readChainLayout,
} from "./chainLayout";

describe("chain layout", () => {
  it("offers the desk fair columns to the desk only", () => {
    expect(columnSetsOfferedTo(true)).toEqual(optionalColumnSets);
    expect(columnSetsOfferedTo(false)).toEqual(optionalColumnSets.filter((set) => set !== "deskFair"));
  });

  it("shows by default the market, the implied volatilities, the ticks and the delta", () => {
    expect(callSideColumns(defaultChainLayout.shownColumnSets)).toEqual([
      "BidImpliedVolatility",
      "BidAmount",
      "BidPrice",
      "AskPrice",
      "AskAmount",
      "AskImpliedVolatility",
      "TheoreticalValue",
      "TradeSignal",
      "VersusMidInTicks",
      "Delta",
    ]);
  });

  it("always keeps bid, ask and theoretical value, and mirrors the puts around the strike", () => {
    expect(callSideColumns([])).toEqual(["BidPrice", "AskPrice", "TheoreticalValue"]);
    expect(putSideColumns(["greeks"])).toEqual(["Theta", "Vega", "Gamma", "TheoreticalValue", "AskPrice", "BidPrice"]);
  });

  it("restores what the trader chose and drops what it no longer understands", () => {
    const layout = readChainLayout(
      JSON.stringify({
        shownColumnSets: ["greeks", "unknown"],
        signalThresholdInTicks: 7,
        isInspectorShown: false,
        columnWidths: { "call-BidPrice": 140, "call-AskPrice": 9_999 },
      }),
    );

    expect(layout).toEqual({
      shownColumnSets: ["greeks"],
      isSmileShown: true,
      isInspectorShown: false,
      columnWidths: { "call-BidPrice": 140 },
      signalThresholdInTicks: 2,
    });
  });

  it("falls back on the default layout when the stored one is unreadable", () => {
    expect(readChainLayout("not json")).toEqual(defaultChainLayout);
    expect(readChainLayout(null)).toEqual({ ...defaultChainLayout });
  });

  it("keeps column widths between 40 and 400 pixels only", () => {
    const layout = readChainLayout(
      JSON.stringify({ columnWidths: { narrow: 39, smallest: 40, largest: 400, wide: 401, text: "120" } }),
    );

    expect(layout.columnWidths).toEqual({ smallest: 40, largest: 400 });
  });

  it("ignores a stored layout that is not an object and values of the wrong kind", () => {
    expect(readChainLayout("3")).toEqual(defaultChainLayout);
    expect(readChainLayout("null")).toEqual(defaultChainLayout);
    const layout = readChainLayout(
      JSON.stringify({
        isSmileShown: "no",
        isInspectorShown: 0,
        signalThresholdInTicks: 4,
        columnWidths: null,
        shownColumnSets: "delta",
      }),
    );
    expect(layout).toEqual({ ...defaultChainLayout, columnWidths: {} });
  });

  it("keeps a hidden smile, a hidden inspector and a chosen signal threshold", () => {
    const layout = readChainLayout(
      JSON.stringify({ isSmileShown: false, isInspectorShown: false, signalThresholdInTicks: 5 }),
    );

    expect([layout.isSmileShown, layout.isInspectorShown, layout.signalThresholdInTicks]).toEqual([false, false, 5]);
  });
});
