export const optionRightCodes = { call: 0, put: 1 } as const;
type OptionRightCode = (typeof optionRightCodes)[keyof typeof optionRightCodes];

export type OptionContractRow = {
  optionId: string;
  symbol: string;
  underlyingSymbol: string;
  right: OptionRightCode;
  strike: number;
  expiryDate: string;
};

export type OptionContractPage = { contracts: OptionContractRow[]; nextPageAfterSymbol: string | null };

export class ContractPageCursors {
  private readonly cursorsByStartRow = new Map<number, string | null>([[0, null]]);

  cursorFor(startRow: number): string | null | undefined {
    return this.cursorsByStartRow.get(startRow);
  }

  remember(startRow: number, page: OptionContractPage): number {
    const endRow = startRow + page.contracts.length;
    if (page.nextPageAfterSymbol !== null) {
      this.cursorsByStartRow.set(endRow, page.nextPageAfterSymbol);
      return -1;
    }
    return endRow;
  }

  forgetAll(): void {
    this.cursorsByStartRow.clear();
    this.cursorsByStartRow.set(0, null);
  }
}
