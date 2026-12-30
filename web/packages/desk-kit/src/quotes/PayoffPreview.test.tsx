import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import { PayoffPreview } from "./PayoffPreview";
import type { PayoffLeg } from "./payoff";

const spaced = (text: string | null | undefined) => text?.replace(/\s/g, " ") ?? "";
const callSpread: PayoffLeg[] = [
  { strike: 60_000, right: "Call", ratio: 1, direction: "Buy" },
  { strike: 65_000, right: "Call", ratio: 1, direction: "Sell" },
];

describe("payoff preview of the ticket", () => {
  it.each(["fr", "en"] as const)(
    "says in %s what the client pays, the most it can lose and where it profits",
    async (language) => {
      const previous = i18next.language;
      await i18next.changeLanguage(language);
      const formatters = formattersFor(language);
      render(<PayoffPreview legs={callSpread} premiumPerPackage={2_000} units={1} />);

      const sentence = within(screen.getByRole("figure", { name: i18next.t("quotes.payoff.title") })).getAllByRole(
        "listitem",
      );
      expect(sentence.map((item) => spaced(item.textContent))).toEqual(
        [
          i18next.t("quotes.payoff.sentence.firm.pays", { amount: formatters.price.format(2_000) }),
          i18next.t("quotes.payoff.sentence.mostLoss", { amount: formatters.price.format(2_000) }),
          i18next.t("quotes.payoff.sentence.profit.above", { level: formatters.strike.format(62_000) }),
        ].map(spaced),
      );
      expect(document.querySelectorAll(".payoff-breakeven")).toHaveLength(1);
      await i18next.changeLanguage(previous);
    },
  );

  it("keeps the breakeven of a far strike in the picture", () => {
    render(
      <PayoffPreview
        legs={[{ strike: 40_000, right: "Call", ratio: 1, direction: "Buy" }]}
        premiumPerPackage={20_000}
        units={1}
      />,
    );

    expect(document.querySelectorAll(".payoff-breakeven")).toHaveLength(1);
  });

  it("tells nothing before the price is known, the shape still drawn", () => {
    render(<PayoffPreview legs={callSpread} premiumPerPackage={null} units={1} />);

    expect(screen.queryAllByRole("listitem")).toHaveLength(0);
    expect(screen.getByRole("img", { name: i18next.t("quotes.payoff.chart") })).toBeInTheDocument();
  });
});
