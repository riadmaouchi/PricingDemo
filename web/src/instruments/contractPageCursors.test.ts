import { ContractPageCursors, type OptionContractPage, optionRightCodes } from "./contractPageCursors";

function pageOf(size: number, nextPageAfterSymbol: string | null): OptionContractPage {
  return {
    contracts: Array.from({ length: size }, (_, index) => ({
      optionId: `id-${index}`,
      symbol: `BTC-${index}`,
      underlyingSymbol: "BTC",
      right: optionRightCodes.call,
      strike: 1_000 + index,
      expiryDate: "2026-12-25",
    })),
    nextPageAfterSymbol,
  };
}

describe("ContractPageCursors", () => {
  it("starts browsing from the first symbol", () => {
    expect(new ContractPageCursors().cursorFor(0)).toBeNull();
  });

  it("remembers the cursor of the next block and reports an unknown total while pages remain", () => {
    const cursors = new ContractPageCursors();

    expect(cursors.remember(0, pageOf(200, "BTC-199"))).toBe(-1);
    expect(cursors.cursorFor(200)).toBe("BTC-199");
  });

  it("reports the total row count once the last page is reached", () => {
    const cursors = new ContractPageCursors();
    cursors.remember(0, pageOf(200, "BTC-199"));

    expect(cursors.remember(200, pageOf(37, null))).toBe(237);
  });

  it("cannot jump to a block whose cursor is not known yet", () => {
    expect(new ContractPageCursors().cursorFor(400)).toBeUndefined();
  });

  it("forgets every cursor when the filter changes", () => {
    const cursors = new ContractPageCursors();
    cursors.remember(0, pageOf(200, "BTC-199"));

    cursors.forgetAll();

    expect(cursors.cursorFor(200)).toBeUndefined();
    expect(cursors.cursorFor(0)).toBeNull();
  });
});
