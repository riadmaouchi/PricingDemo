import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it } from "vitest";
import { HedgeRouting } from "./HedgeRouting";
import { hedgeOf, routedHedgeOf } from "./hedgeOrderMessages.testkit";

const plain = (text: string | null) => (text ?? "").replace(/\s/g, " ");
const cellsOf = (row: HTMLElement | undefined) =>
  [...(row?.querySelectorAll("th, td") ?? [])].map((cell) => plain(cell.textContent));

describe("HedgeRouting", () => {
  it("shows the orders of a hedge, what each venue answered and the gain over the best single venue", () => {
    render(<HedgeRouting hedges={[routedHedgeOf()]} awaited={null} />);

    const rows = within(screen.getByRole("table", { hidden: true })).getAllByRole("row", { hidden: true });
    expect(plain(document.querySelector("summary")?.textContent ?? "")).toBe(
      "Ordres envoyés aux plateformes : 3 · renvoyés 1 · refusés 1 · gain sur la meilleure plateforme seule 12,50 $",
    );
    expect(cellsOf(rows[1])).toEqual([
      "Achat BTC",
      "seule : Kraken à 50 010,00",
      expect.stringMatching(/^4/),
      "",
      expect.stringMatching(/^3/),
      "50 000,00",
      "gain sur la meilleure plateforme seule 12,50 $",
    ]);
    expect([cellsOf(rows[2]).at(-1), cellsOf(rows[3]).at(-1), cellsOf(rows[4]).at(-1)]).toEqual([
      "En partie",
      "Refusé (halted)",
      "Exécuté",
    ]);
    expect([cellsOf(rows[2])[6], cellsOf(rows[3])[6]]).toEqual(["49 990,00", ""]);
    expect(cellsOf(rows[4]).slice(0, 2)).toEqual(["renvoi", "Bitstamp"]);
  });

  it("says when no venue could take the hedge alone", () => {
    render(<HedgeRouting hedges={[routedHedgeOf({ BestVenue: null, SavedAgainstBestVenue: null })]} awaited={[]} />);

    expect(screen.getByText(i18next.t("hedgeRouting.noBest"))).toBeInTheDocument();
    expect(document.querySelector("summary")?.textContent).not.toContain("gain");
  });

  it("warns about each hedge waiting for a venue, and shows no table without an order", () => {
    render(
      <HedgeRouting
        hedges={[hedgeOf()]}
        awaited={[{ HedgeId: "hedge-9", UnderlyingSymbol: "ETH", Side: "Sell", Units: "2" }]}
      />,
    );

    expect(plain(screen.getByRole("listitem").textContent)).toMatch(/^Vente 2.* ETH en attente/);
    expect(screen.queryByRole("table", { hidden: true })).not.toBeInTheDocument();
  });
});
