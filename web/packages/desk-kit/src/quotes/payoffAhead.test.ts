import { applyTraderBoardMessage, type TraderBoardMessage } from "../chains/traderBoard";
import { type MeasureValues, traderBoardMessage } from "../chains/traderBoardMessages.testkit";
import { type PayoffLeg, payoffAtExpiry, payoffSummaryOf } from "./payoff";
import {
  chanceOfGain,
  cumulativeNormal,
  gainAhead,
  type PayoffMarket,
  payoffMarketOf,
  volatilityAt,
} from "./payoffAhead";

const call: PayoffLeg = { strike: 100, right: "Call", ratio: 1, direction: "Buy" };
const put: PayoffLeg = { ...call, right: "Put" };
const market: PayoffMarket = {
  spot: 100,
  forward: 100 * Math.exp(0.05),
  yearsToExpiry: 1,
  smile: [{ strike: 100, volatility: 0.2 }],
};
const now = { spot: 100, yearsAhead: 0, volatilityShift: 0 };
const boardOf = (message: Partial<TraderBoardMessage> & { values?: MeasureValues }) => {
  const application = applyTraderBoardMessage(null, traderBoardMessage(message));
  if (!("board" in application)) {
    throw new Error("the board was not applied");
  }
  return application.board;
};
const aYearBefore = Date.UTC(2025, 11, 25, 8);

describe("gain of a package before its expiry", () => {
  it("values an option as the textbook of Black and Scholes does", () => {
    expect(gainAhead([call], 0, 1, market, now)).toBeCloseTo(10.4506, 3);
    expect(gainAhead([put], 0, 1, market, now)).toBeCloseTo(5.5735, 3);
    expect(cumulativeNormal(0)).toBeCloseTo(0.5, 7);
    expect(cumulativeNormal(1.959964)).toBeCloseTo(0.975, 6);
    expect(cumulativeNormal(-1.959964)).toBeCloseTo(0.025, 6);
  });

  it("keeps the parity of calls and puts wherever the price, the date and the volatility go", () => {
    const ahead = { spot: 120, yearsAhead: 0.4, volatilityShift: 0.1 };
    const difference = gainAhead([call, { ...put, direction: "Sell" }], 0, 1, market, ahead);

    expect(difference).toBeCloseTo(120 - 100 * Math.exp(-0.05 * 0.6), 5);
  });

  it("joins the payoff at expiry on the last day, premium and units counted", () => {
    const spread: PayoffLeg[] = [call, { ...call, strike: 110, direction: "Sell", ratio: 2 }];
    for (const spot of [0, 90, 105, 130]) {
      expect(gainAhead(spread, 3, 10, market, { ...now, spot, yearsAhead: 1 })).toBeCloseTo(
        payoffAtExpiry(spread, 3, 10, spot),
        8,
      );
    }
    expect(gainAhead([put], 3, 10, market, { ...now, spot: 0 })).toBeCloseTo(970, 8);
  });

  it("gains with the volatility for a buyer, and never lets it fall to nothing", () => {
    const gainWith = (volatilityShift: number) => gainAhead([call], 10, 1, market, { ...now, volatilityShift });

    expect(gainWith(0.1)).toBeGreaterThan(gainWith(0));
    expect(gainWith(-0.3)).toBeCloseTo(100 - 100 * Math.exp(-0.05) - 10, 3);
  });
});

describe("chance of a gain read from the prices of the options", () => {
  const chanceOf = (legs: readonly PayoffLeg[], premium: number, on = market) =>
    chanceOfGain(legs, premium, payoffSummaryOf(legs, premium, 1).breakevens, on);

  it("is the chance to end beyond the breakeven", () => {
    const deviations = (Math.log(100 / 110) + (0.05 - 0.02) * 1) / 0.2;

    expect(chanceOf([call], 10)).toBeCloseTo(cumulativeNormal(deviations), 6);
    expect(chanceOf([{ ...call, direction: "Sell" }], -10)).toBeCloseTo(1 - cumulativeNormal(deviations), 6);
  });

  it("adds both sides of a straddle, and completes the chance of its seller", () => {
    const bought = chanceOf([call, put], 16);

    expect(bought).toBeGreaterThan(0.3);
    expect(bought).toBeLessThan(0.5);
    expect(
      chanceOf(
        [call, put].map((leg) => ({ ...leg, direction: "Sell" as const })),
        -16,
      ),
    ).toBeCloseTo(1 - bought, 6);
  });

  it("is certain when every price gains and none when none does", () => {
    expect(chanceOf([call], -1)).toBeCloseTo(1, 6);
    expect(chanceOf([{ ...call, direction: "Sell" }], 1)).toBe(0);
  });
});

describe("market a payoff is read on", () => {
  it("reads the smile strike by strike, straight between two strikes and flat beyond", () => {
    const read = payoffMarketOf(
      boardOf({
        Composition: {
          OptionIds: ["a", "b", "c", "d"],
          IsCall: [true, true, true, false],
          Strikes: [120, 80, 100, 90],
        },
        values: { ModelVolatility: [0.4, 0.6, 0.5, Number.NaN] },
      }),
      aYearBefore,
    );

    expect(read).toMatchObject({ spot: 60_000, forward: 60_180, yearsToExpiry: 1 });
    const volatilities = [70, 80, 95, 110, 130].map((strike) => volatilityAt(read as PayoffMarket, strike));
    expect(volatilities.map((volatility) => Number(volatility.toFixed(6)))).toEqual([0.6, 0.6, 0.525, 0.45, 0.4]);
  });

  it("falls back on the volatility of the chain, and gives nothing without any or once expired", () => {
    expect(payoffMarketOf(boardOf({}), aYearBefore)?.smile).toEqual([{ strike: 60_180, volatility: 0.55 }]);
    expect(payoffMarketOf(boardOf({ ModelVolatility: 0 }), aYearBefore)).toBeNull();
    expect(payoffMarketOf(boardOf({ IsExpired: true }), aYearBefore)).toBeNull();
    expect(payoffMarketOf(boardOf({ SpotPrice: 0 }), aYearBefore)).toBeNull();
    expect(payoffMarketOf(boardOf({}), Date.UTC(2026, 11, 25, 8))).toBeNull();
  });
});
