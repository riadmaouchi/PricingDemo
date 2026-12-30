import { fireEvent, render, screen } from "@testing-library/react";
import { FullSheetView } from "./FullSheetView";
import { packageRowsIn } from "./packageForTheTicket";
import type { SheetRow } from "./pricingSheet";

const row: SheetRow = {
  id: "r1",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: "60000",
  right: "Call",
  quantity: "1",
  side: "Buy",
  volatility: "61",
};

vi.mock("./PricingSheetView", () => ({
  PricingSheetView: ({ onCalculate }: { onCalculate: (rows: SheetRow[]) => void }) => (
    <button type="button" onClick={() => onCalculate([row])}>
      calculate
    </button>
  ),
}));

describe("full screen sheet", () => {
  it("opens the station with the package it carries", () => {
    render(<FullSheetView />);

    fireEvent.click(screen.getByText("calculate"));

    expect(window.location.pathname).toBe("/station");
    expect(packageRowsIn(window.history.state)).toEqual([row]);
    window.history.replaceState(null, "", "/");
  });

  it("reads no package from a page opened another way", () => {
    for (const state of [null, {}, { packageRows: "x" }, { packageRows: [{ id: 3 }] }]) {
      expect(packageRowsIn(state)).toBeNull();
    }
  });
});
