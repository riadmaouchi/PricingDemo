// @vitest-environment jsdom

import {
  arbitragesOf,
  crossedMarketOf,
  isCrossedMarket,
  optionFeeOf,
  takerFeeOf,
  unknownVenueTakerFee,
  venueLabelOf,
} from "@pricing/desk-kit/chains/crossedMarkets";
import type { OptionSideValues, StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { startDeskTranslations } from "@pricing/desk-kit/i18n/deskLanguage";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { CrossVenueArbitrages } from "./ChainOpportunities";
import { OptionInspector } from "./OptionInspector";

startDeskTranslations();

const venueNames = ["deribit", "binance", "bybit", "okx"];
const spot = 60_000;

function quoted(
  bid: number,
  ask: number,
  bidVenue: number,
  askVenue: number,
  amounts: [number, number] = [2, 5],
): OptionSideValues {
  return {
    TheoreticalValue: (bid + ask) / 2,
    Delta: 0.5,
    Gamma: 0.0001,
    Vega: 80,
    Theta: -40,
    Rho: 10,
    BidPrice: bid,
    AskPrice: ask,
    BidImpliedVolatility: 0.5,
    MidImpliedVolatility: 0.5,
    AskImpliedVolatility: 0.5,
    MarkImpliedVolatility: 0.5,
    TickSize: 5,
    BidAmount: amounts[0],
    AskAmount: amounts[1],
    ModelVolatility: 0.5,
    BidVenue: bidVenue,
    AskVenue: askVenue,
    DeskFairValue: Number.NaN,
    DeskVolatility: Number.NaN,
  };
}

function rowAt(strike: number, call: OptionSideValues | null, put: OptionSideValues | null = null): StrikeRow {
  return { strike, call, put, moneyness: "at-the-money" };
}

describe("a market crossed between venues", () => {
  afterEach(cleanup);

  it("costs the taker fee of each venue: three basis points of the underlying, capped at a share of the premium that differs by venue", () => {
    expect(optionFeeOf(spot, 30_000)).toBeCloseTo(18);
    expect(optionFeeOf(spot, 100)).toBeCloseTo(12.5);
    expect(optionFeeOf(spot, 100, takerFeeOf(venueNames, 3))).toBeCloseTo(7);
    expect(optionFeeOf(spot, 100, takerFeeOf(venueNames, 1))).toBeCloseTo(10);
    expect(takerFeeOf(venueNames, 0)).toEqual({ ofUnderlying: 0.0003, maximumOfPremium: 0.125 });
    expect(takerFeeOf(["kraken"], 0)).toBe(unknownVenueTakerFee);
    expect(takerFeeOf(venueNames, Number.NaN)).toBe(unknownVenueTakerFee);
  });

  it("charges each leg the fee of the venue it trades on", () => {
    const cheapPremiums = quoted(150, 100, 2, 3);

    expect(crossedMarketOf(cheapPremiums, spot, venueNames)?.feesInDollars).toBeCloseTo(18 + 7);
  });

  it("buys on the venue of the ask, sells on the venue of the bid and keeps what remains after both fees", () => {
    const crossed = crossedMarketOf(quoted(30_180, 30_115, 2, 3), spot, venueNames);

    expect(crossed).toMatchObject({
      buyVenue: "OKX",
      sellVenue: "Bybit",
      buyPrice: 30_115,
      sellPrice: 30_180,
      amount: 2,
    });
    expect(crossed?.grossInDollars).toBeCloseTo(65);
    expect(crossed?.feesInDollars).toBeCloseTo(36);
    expect(crossed?.netInDollars).toBeCloseTo(29);
  });

  it("is neither a locked nor a one-sided nor an ordinary market", () => {
    expect(isCrossedMarket(quoted(100, 100, 0, 1))).toBe(false);
    expect(isCrossedMarket(quoted(100, Number.NaN, 0, -1))).toBe(false);
    expect(isCrossedMarket(quoted(95, 100, 0, 1))).toBe(false);
    expect(isCrossedMarket(null)).toBe(false);
    expect(crossedMarketOf(quoted(30_180, 30_115, 2, 3), Number.NaN, venueNames)).toBeNull();
    expect(crossedMarketOf(quoted(30_180, 30_115, 2, 3), 0, venueNames)).toBeNull();
    expect(crossedMarketOf(quoted(30_180, 30_115, 2, 3, [Number.NaN, 5]), spot, venueNames)?.amount).toBe(5);
    expect(crossedMarketOf(quoted(30_180, 30_115, 2, 3, [Number.NaN, Number.NaN]), spot, venueNames)?.amount).toBeNaN();
  });

  it("names the venues the board lists and shows a dash for an unknown one", () => {
    expect(venueLabelOf(venueNames, 1)).toBe("Binance");
    expect(venueLabelOf(["kraken"], 0)).toBe("kraken");
    expect(venueLabelOf(venueNames, Number.NaN)).toBe("—");
    expect(venueLabelOf(venueNames, 7)).toBe("—");
    expect(venueLabelOf(venueNames, -1)).toBe("—");
    expect(venueLabelOf(venueNames, 1.5)).toBe("—");
  });

  it("lists only the arbitrages left after fees, the most profitable first, and none on an unreliable market", () => {
    const rows = [
      rowAt(30_000, quoted(30_180, 30_115, 2, 3)),
      rowAt(35_000, quoted(25_220, 25_200, 2, 0)),
      rowAt(54_000, null, quoted(1_300, 1_145, 0, 1)),
    ];

    const arbitrages = arbitragesOf(rows, spot, venueNames, true, 6);

    expect(arbitrages.map(({ strike, side }) => [strike, side])).toEqual([
      [54_000, "put"],
      [30_000, "call"],
    ]);
    expect(arbitragesOf(rows, spot, venueNames, true, 1)).toHaveLength(1);
    expect(arbitragesOf(rows, spot, venueNames, false, 6)).toEqual([]);
  });

  it("has its own card, with the option and the net gain first, then where to buy and where to sell", () => {
    const onSelectStrike = vi.fn();
    render(
      <CrossVenueArbitrages
        rows={[rowAt(30_000, quoted(30_180, 30_115, 2, 3))]}
        isMarketReliable
        onSelectStrike={onSelectStrike}
        spotPrice={spot}
        venueNames={venueNames}
      />,
    );

    const arbitrages = screen.getByRole("region", { name: "Arbitrages entre plateformes" });
    const arbitrage = within(arbitrages).getByRole("button", {
      name: /^30\s000 Call \+29,00\s\$ net Acheter sur OKX 30\s115,00 Vendre sur Bybit 30\s180,00 × 2$/,
    });
    fireEvent.click(arbitrage);
    expect(onSelectStrike).toHaveBeenCalledWith(30_000);
  });

  it("shows no card when no venue crosses another beyond the fees", () => {
    const { container } = render(
      <CrossVenueArbitrages
        rows={[]}
        isMarketReliable
        onSelectStrike={() => {}}
        spotPrice={spot}
        venueNames={venueNames}
      />,
    );

    expect(container).toBeEmptyDOMElement();
  });

  it("is explained in the inspector, within the fees or as an arbitrage", () => {
    render(
      <OptionInspector
        row={rowAt(30_000, quoted(30_180, 30_115, 2, 3), quoted(310, 305, 0, 1))}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        spotPrice={spot}
        venueNames={venueNames}
      />,
    );

    expect(screen.getByTestId("crossed-Call")).toHaveTextContent(
      /Call croisé : ask OKX 30\s115,00 < bid Bybit 30\s180,00, 29,00 \$ net après 36,00 \$ de frais/,
    );
    expect(screen.getByTestId("crossed-Put")).toHaveTextContent(/dans les frais/);
  });
});
