import ChainGrid from "@pricing/desk-kit/chains/ChainGrid";
import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { render, screen, waitFor, within } from "@testing-library/react";
import { userEvent } from "vitest/browser";

const atTheMoneyIndex = 150;

const strikes: StrikeRow[] = Array.from({ length: 300 }, (_, index) => ({
  strike: 30_000 + index * 200,
  call: null,
  put: null,
  callOptionId: `c-${index}`,
  putOptionId: `p-${index}`,
  moneyness:
    index === atTheMoneyIndex ? "at-the-money" : index < atTheMoneyIndex ? "in-the-money-call" : "in-the-money-put",
}));

function showChain(onSelectStrike = vi.fn(), onRequestQuote = vi.fn()) {
  render(
    <div style={{ width: 1200, height: 600 }}>
      <ChainGrid rows={strikes} selectedStrike={null} onSelectStrike={onSelectStrike} onRequestQuote={onRequestQuote} />
    </div>,
  );
  return { onSelectStrike, onRequestQuote };
}

const chainOf = (rows: StrikeRow[]) => (
  <div style={{ width: 1200, height: 600 }}>
    <ChainGrid rows={rows} selectedStrike={null} onSelectStrike={vi.fn()} />
  </div>
);

const rowOf = (strike: number) =>
  waitFor(() => {
    const row = document.querySelector<HTMLElement>(`.ag-row[row-id="${strike}"]`);
    if (!row) {
      throw new Error(`the strike ${strike} is not drawn`);
    }
    return row;
  });

describe("the option chain in a real browser", () => {
  it("draws only the strikes in view and opens on the one at the money", async () => {
    showChain();

    const atTheMoney = await rowOf(60_000);
    const board = document.querySelector("[role=grid]")?.getBoundingClientRect() ?? new DOMRect();

    await waitFor(() => {
      const row = atTheMoney.getBoundingClientRect();
      expect(row.height).toBeGreaterThan(0);
      expect(Math.abs(row.top - (board.top + board.height / 2))).toBeLessThan(board.height / 4);
    });
    expect(document.querySelectorAll(".ag-row").length).toBeLessThan(80);
    expect(document.querySelector('.ag-row[row-id="30000"]')).toBeNull();
  });

  it("opens on the strike at the money when the strikes arrive after the board", async () => {
    const { rerender } = render(chainOf([]));
    await screen.findByText("No theoretical value yet");

    rerender(chainOf(strikes));

    expect((await rowOf(60_000)).getBoundingClientRect().height).toBeGreaterThan(0);
  });

  it("moves the inspected row and the forward line while the values of the rows stay the same", async () => {
    const chainAt = (selectedStrike: number, forward: number) => (
      <div style={{ width: 1200, height: 600 }}>
        <ChainGrid rows={strikes} selectedStrike={selectedStrike} onSelectStrike={vi.fn()} forward={forward} />
      </div>
    );
    const strikeWith = (rowClass: string) => document.querySelector(`.${rowClass} .cell-strike`)?.textContent;
    const { rerender } = render(chainAt(60_000, 60_100));
    await waitFor(() =>
      expect([strikeWith("row-inspected"), strikeWith("row-below-the-forward-line")]).toEqual(["60,000", "60,200"]),
    );

    rerender(chainAt(60_400, 60_500));

    await waitFor(() =>
      expect([strikeWith("row-inspected"), strikeWith("row-below-the-forward-line")]).toEqual(["60,400", "60,600"]),
    );
  });

  it("fits every column of both sides in the board, beyond the first three", async () => {
    showChain();
    await rowOf(60_000);

    await waitFor(() => {
      const columns = [...document.querySelectorAll(".ag-header-cell[col-id]")];
      expect(columns.length).toBeGreaterThan(10);
      expect(columns.every((column) => column.getBoundingClientRect().width > 0)).toBe(true);
    });
  });

  it("selects the strike of the row clicked, and asks for a price without selecting it", async () => {
    const { onSelectStrike, onRequestQuote } = showChain();
    const row = await rowOf(60_000);
    await userEvent.click(await within(row).findByRole("button", { name: /Call 60,000/ }));
    expect(onRequestQuote).toHaveBeenCalledExactlyOnceWith(60_000, "call");
    expect(onSelectStrike).not.toHaveBeenCalled();

    await userEvent.click(within(row).getByText("60,000"));
    expect(onSelectStrike).toHaveBeenCalledExactlyOnceWith(60_000);
  });
});
