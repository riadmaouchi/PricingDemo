import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import { PayoffPreview } from "./PayoffPreview";
import type { PayoffLeg } from "./payoff";
import { chanceOfGain, gainAhead } from "./payoffAhead";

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

  it("moves the gain before expiry with the date and the volatility, the chance of a profit beside the breakeven", async () => {
    const market = {
      spot: 60_000,
      forward: 60_200,
      yearsToExpiry: 30 / 365,
      smile: [{ strike: 60_000, volatility: 0.5 }],
    };
    const call: PayoffLeg[] = [{ strike: 60_000, right: "Call", ratio: 1, direction: "Buy" }];
    const { rerender } = render(<PayoffPreview legs={call} premiumPerPackage={3_500} units={1} market={market} />);
    const formatters = formattersFor("fr");
    const curve = () => document.querySelector(".payoff-chart .payoff-ahead")?.getAttribute("points");
    const unmoved = () => spaced(screen.getByText(i18next.t("quotes.ahead.atTheSpot")).textContent);
    const gainOn = (days: number, volatilityPoints: number) =>
      spaced(
        formatters.priceChange.format(
          gainAhead(call, 3_500, 1, market, {
            spot: 60_000,
            yearsAhead: days / 365,
            volatilityShift: volatilityPoints / 100,
          }),
        ),
      );
    const [first, date, volatility] = [
      curve(),
      screen.getByLabelText(i18next.t("quotes.ahead.date")),
      screen.getByLabelText(i18next.t("quotes.ahead.volatility")),
    ];
    expect(date).toHaveAttribute("max", "30");
    expect(date).toHaveAttribute("aria-valuetext", i18next.t("quotes.ahead.today"));
    expect(unmoved()).toContain(gainOn(0, 0));

    fireEvent.change(date, { target: { value: "10" } });
    expect(date).toHaveAttribute("aria-valuetext", i18next.t("quotes.ahead.inDays", { count: 10 }));
    expect(unmoved()).toContain(gainOn(10, 0));
    fireEvent.change(volatility, { target: { value: "-5" } });
    expect(unmoved()).toContain(gainOn(10, -5));
    expect(curve()).not.toBe(first);

    const chance = screen.getByText(i18next.t("quotes.ahead.chance")).nextElementSibling;
    expect(spaced(chance?.textContent)).toBe(
      spaced(formatters.percent.format(chanceOfGain(call, 3_500, [63_500], market))),
    );

    rerender(<PayoffPreview legs={call} premiumPerPackage={null} units={1} market={market} />);
    expect(curve()).toBeUndefined();
    expect(screen.queryByText(i18next.t("quotes.ahead.chance"))).toBeNull();
  });
});
