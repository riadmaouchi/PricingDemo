import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it } from "vitest";
import { HedgeFees } from "./HedgeFees";
import { hedgeOf } from "./hedgeOrderMessages.testkit";

const cellsOf = (row: HTMLElement) =>
  [...row.querySelectorAll("th, td")].map((cell) => (cell.textContent ?? "").replace(/\s/g, " "));

describe("HedgeFees", () => {
  it("adds up the fees and details them hedge by hedge and venue by venue", () => {
    const { rerender } = render(<HedgeFees hedges={[hedgeOf()]} />);
    rerender(<HedgeFees hedges={[hedgeOf(), hedgeOf({ HedgeId: "hedge-2", Side: "Sell", Fees: "100" })]} />);

    const rows = within(screen.getByRole("table", { hidden: true })).getAllByRole("row", { hidden: true });
    const amount = (value: number) => new Intl.NumberFormat("fr-FR", { minimumFractionDigits: 2 }).format(value);
    const plain = (text: string) => text.replace(/\s/g, " ");
    expect(plain(document.querySelector("summary")?.textContent ?? "")).toBe(
      plain(i18next.t("hedgeFees.total", { fees: amount(900), count: 2 })),
    );
    expect(rows).toHaveLength(7);
    expect(cellsOf(rows[1] as HTMLElement)).toEqual([
      `${i18next.t("hedgeOrders.buy")} BTC`,
      i18next.t("hedgeFees.allVenues"),
      expect.stringMatching(/^3/),
      plain(amount(50_000)),
      plain(amount(800)),
      expect.stringMatching(/^53,33/),
    ]);
    expect(cellsOf(rows[2] as HTMLElement).slice(0, 2)).toEqual(["", "Bitstamp"]);
    expect(cellsOf(rows[3] as HTMLElement)[1]).toBe("Kraken");
    expect(cellsOf(rows[4] as HTMLElement)[0]).toBe(`${i18next.t("hedgeOrders.sell")} BTC`);
  });

  it("shows nothing while no hedge was filled on an order book", () => {
    const { container } = render(<HedgeFees hedges={[hedgeOf({ Fees: "0", Shares: [] })]} />);

    expect(container).toBeEmptyDOMElement();
  });
});
