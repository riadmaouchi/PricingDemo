import type { OptionSideValues, StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { ChainOpportunities, CrossVenueArbitrages } from "./ChainOpportunities";

const formatters = formattersFor("fr");
const signedTicks = new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
  maximumFractionDigits: 1,
  signDisplay: "always",
});

function side(overrides: Partial<OptionSideValues> = {}): OptionSideValues {
  return {
    TheoreticalValue: 1_000,
    Delta: 0.5,
    Gamma: 0,
    Vega: 0,
    Theta: 0,
    Rho: 0,
    BidPrice: 990,
    AskPrice: 1_010,
    BidImpliedVolatility: 0.5,
    MidImpliedVolatility: 0.5,
    AskImpliedVolatility: 0.5,
    MarkImpliedVolatility: 0.5,
    TickSize: 5,
    BidAmount: 4,
    AskAmount: 6,
    ModelVolatility: 0.5,
    BidVenue: Number.NaN,
    AskVenue: Number.NaN,
    DeskFairValue: Number.NaN,
    DeskVolatility: Number.NaN,
    ...overrides,
  };
}

function row(strike: number, call: OptionSideValues | null, put: OptionSideValues | null): StrikeRow {
  return { strike, call, put, callOptionId: `c-${strike}`, putOptionId: `p-${strike}`, moneyness: "at-the-money" };
}

const opportunities = () => screen.getByRole("region", { name: i18next.t("opportunities.title") });
const listed = () => within(opportunities()).queryAllByRole("button");

describe("chain opportunities", () => {
  it("names the panel and says there is no market, or no trusted market", () => {
    const { rerender } = render(
      <ChainOpportunities rows={[]} forward={60_000} thresholdInTicks={2} isMarketReliable onSelectStrike={vi.fn()} />,
    );

    expect(within(opportunities()).getByRole("heading", { level: 3 })).toHaveTextContent(
      i18next.t("opportunities.title"),
    );
    expect(within(opportunities()).getByText(i18next.t("opportunities.noMarket"))).toHaveClass("panel-hint");

    rerender(
      <ChainOpportunities
        rows={[row(65_000, side({ TheoreticalValue: 1_100 }), null)]}
        forward={60_000}
        thresholdInTicks={2}
        isMarketReliable={false}
        onSelectStrike={vi.fn()}
      />,
    );

    expect(within(opportunities()).getByText(i18next.t("opportunities.unreliable"))).toBeInTheDocument();
    expect(listed()).toHaveLength(0);
  });

  it("lists out-of-the-money options by edge, with their action, edge in ticks, price and size, and selects one", () => {
    const onSelectStrike = vi.fn();
    render(
      <ChainOpportunities
        rows={[
          row(65_000, side({ TheoreticalValue: 1_030 }), side()),
          row(55_000, side(), side({ TheoreticalValue: 975, BidAmount: Number.NaN })),
        ]}
        forward={60_000}
        thresholdInTicks={4}
        isMarketReliable
        onSelectStrike={onSelectStrike}
      />,
    );

    const [buy, sell] = listed();
    expect(buy).toHaveClass("opportunity", "opportunity--buy");
    expect(buy?.querySelector(".opportunity-option")?.textContent).toBe(
      `${formatters.strike.format(65_000)} ${i18next.t("inspector.call")}`,
    );
    expect(buy?.querySelector(".opportunity-action")?.textContent).toBe(`▲ ${i18next.t("signal.buy")}`);
    expect(buy?.querySelector(".opportunity-edge")?.textContent).toBe(
      i18next.t("opportunities.ticks", { ticks: signedTicks.format(4) }),
    );
    expect(buy?.querySelector(".opportunity-price")?.textContent).toBe(
      `${formatters.price.format(1_010)} × ${formatters.amount.format(6)}`,
    );

    expect(sell).toHaveClass("opportunity--near");
    expect(sell?.querySelector(".opportunity-option")?.textContent).toBe(
      `${formatters.strike.format(55_000)} ${i18next.t("inspector.put")}`,
    );
    expect(sell?.querySelector(".opportunity-action")?.textContent).toBe(`▼ ${i18next.t("signal.sell")}`);
    expect(sell?.querySelector(".opportunity-edge")?.textContent).toBe(
      i18next.t("opportunities.ticks", { ticks: signedTicks.format(3) }),
    );
    expect(sell?.querySelector(".opportunity-price")?.textContent).toBe(formatters.price.format(990));
    expect(within(opportunities()).getByRole("list")).toHaveClass("opportunities-list");

    fireEvent.click(sell as HTMLElement);

    expect(onSelectStrike).toHaveBeenCalledWith(55_000);
  });

  it("shows at most six opportunities", () => {
    const rows = [61_000, 62_000, 63_000, 64_000, 65_000, 66_000, 67_000].map((strike) =>
      row(strike, side({ TheoreticalValue: 1_020 }), null),
    );
    render(
      <ChainOpportunities
        rows={rows}
        forward={60_000}
        thresholdInTicks={0}
        isMarketReliable
        onSelectStrike={vi.fn()}
      />,
    );

    expect(listed()).toHaveLength(6);
  });
});

describe("cross-venue arbitrages", () => {
  const crossed = side({ BidPrice: 1_200, AskPrice: 1_000, BidVenue: 0, AskVenue: 1, BidAmount: 3, AskAmount: 5 });
  const arbitrages = () => screen.getByRole("region", { name: i18next.t("crossed.title") });

  it("shows nothing without an arbitrage, nor on a market the desk does not trust", () => {
    const { container, rerender } = render(
      <CrossVenueArbitrages
        rows={[row(60_000, side(), side())]}
        spotPrice={60_000}
        venueNames={["deribit", "okx"]}
        isMarketReliable
        onSelectStrike={vi.fn()}
      />,
    );
    expect(container).toBeEmptyDOMElement();

    rerender(
      <CrossVenueArbitrages
        rows={[row(60_000, crossed, null)]}
        spotPrice={60_000}
        venueNames={["deribit", "okx"]}
        isMarketReliable={false}
        onSelectStrike={vi.fn()}
      />,
    );
    expect(container).toBeEmptyDOMElement();
  });

  it("lists each arbitrage with its net gain, where to buy and sell and the size, and selects its strike", () => {
    const onSelectStrike = vi.fn();
    render(
      <CrossVenueArbitrages
        rows={[
          row(
            60_000,
            crossed,
            side({ BidPrice: 1_100, AskPrice: 1_000, BidVenue: 0, AskVenue: 1, BidAmount: 0, AskAmount: 0 }),
          ),
        ]}
        spotPrice={60_000}
        venueNames={["deribit", "okx"]}
        isMarketReliable
        onSelectStrike={onSelectStrike}
      />,
    );

    expect(within(arbitrages()).getByRole("heading", { level: 3 })).toHaveTextContent(i18next.t("crossed.title"));
    expect(arbitrages().querySelector(".side-card-count")).toHaveTextContent("2");
    const [best, second] = within(arbitrages()).getAllByRole("button");
    const fees = Math.min(0.0003 * 60_000, 0.125 * 1_000) + Math.min(0.0003 * 60_000, 0.125 * 1_200);
    expect(best).toHaveClass("arbitrage");
    expect(best?.querySelector(".arbitrage-option")?.textContent).toBe(
      `${formatters.strike.format(60_000)} ${i18next.t("inspector.call")}`,
    );
    expect(best?.querySelector(".arbitrage-net")?.textContent).toBe(
      i18next.t("crossed.net", { net: formatters.price.format(200 - fees) }),
    );
    expect(best?.querySelector(".arbitrage-leg--buy .arbitrage-leg-side")?.textContent).toBe(
      i18next.t("crossed.buyOn", { venue: "OKX" }),
    );
    expect(best?.querySelector(".arbitrage-leg--buy .arbitrage-leg-price")?.textContent).toBe(
      formatters.price.format(1_000),
    );
    expect(best?.querySelector(".arbitrage-leg--sell .arbitrage-leg-side")?.textContent).toBe(
      i18next.t("crossed.sellOn", { venue: "Deribit" }),
    );
    expect(best?.querySelector(".arbitrage-leg--sell .arbitrage-leg-price")?.textContent).toBe(
      formatters.price.format(1_200),
    );
    expect(best?.querySelector(".arbitrage-arrow")).toHaveAttribute("aria-hidden", "true");
    expect(best?.querySelector(".arbitrage-size")?.textContent).toBe(
      i18next.t("crossed.size", { amount: formatters.amount.format(3) }),
    );
    expect(second?.querySelector(".arbitrage-option")?.textContent).toBe(
      `${formatters.strike.format(60_000)} ${i18next.t("inspector.put")}`,
    );
    expect(second?.querySelector(".arbitrage-size")?.textContent).toBe("");

    fireEvent.click(best as HTMLElement);

    expect(onSelectStrike).toHaveBeenCalledWith(60_000);
  });
});
