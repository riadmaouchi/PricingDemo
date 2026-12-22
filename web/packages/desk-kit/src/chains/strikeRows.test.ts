import {
  boardAgeInSeconds,
  buildStrikeRows,
  classifyMoneyness,
  frozenBoardAfterMilliseconds,
  isBoardFrozenAt,
  marketMidOf,
  nearestStrikeToSpot,
  spotAgeInSeconds,
} from "./strikeRows";
import { optionMeasures, type TraderBoard } from "./traderBoard";
import { measuresFor } from "./traderBoardMessages.testkit";

function boardOf(options: { isCall: boolean; strike: number; theoreticalValue: number }[]): TraderBoard {
  return {
    Sequence: 7,
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    ValuedAtUnixMilliseconds: 10_000,
    SpotPrice: 60_000,
    SpotQuotedAtUnixMilliseconds: 8_000,
    PricingParametersVersion: 3,
    IsSpotStale: false,
    IsExpired: false,
    Composition: {
      OptionIds: options.map((_, index) => `option-${index}`),
      IsCall: options.map((option) => option.isCall),
      Strikes: options.map((option) => option.strike),
    },
    ModelVolatility: 0.55,
    Forward: 60_180,
    MeasureNames: [...optionMeasures],
    VenueNames: [],
    Measures: measuresFor(
      {
        TheoreticalValue: options.map((option) => option.theoreticalValue),
        Delta: options.map(() => 0.5),
        Gamma: options.map(() => 0.01),
        Vega: options.map(() => 10),
        Theta: options.map(() => -5),
        BidPrice: options.map((option) => option.theoreticalValue - 10),
        AskPrice: options.map((option) => option.theoreticalValue + 10),
      },
      options.length,
    ),
  };
}

describe("buildStrikeRows", () => {
  it("pairs the call and the put of each strike on one row ordered by strike", () => {
    const rows = buildStrikeRows(
      boardOf([
        { isCall: false, strike: 65_000, theoreticalValue: 7_100 },
        { isCall: true, strike: 55_000, theoreticalValue: 6_200 },
        { isCall: true, strike: 65_000, theoreticalValue: 2_400 },
        { isCall: false, strike: 55_000, theoreticalValue: 900 },
      ]),
    );

    expect(rows.map((row) => row.strike)).toEqual([55_000, 65_000]);
    expect(rows[0]?.call?.TheoreticalValue).toBe(6_200);
    expect(rows[0]?.put?.TheoreticalValue).toBe(900);
    expect(rows[1]?.call?.TheoreticalValue).toBe(2_400);
    expect(rows[1]?.put?.TheoreticalValue).toBe(7_100);
  });

  it("leaves the missing side empty when only one right is listed", () => {
    const rows = buildStrikeRows(boardOf([{ isCall: true, strike: 70_000, theoreticalValue: 1_000 }]));

    expect(rows[0]?.put).toBeNull();
    expect(rows[0]?.call?.Gamma).toBe(0.01);
  });
});

describe("classifyMoneyness", () => {
  it("flags strikes within half a percent of spot as at the money", () => {
    expect(classifyMoneyness(60_300, 60_000)).toBe("at-the-money");
    expect(classifyMoneyness(59_700, 60_000)).toBe("at-the-money");
    expect(classifyMoneyness(60_301, 60_000)).toBe("in-the-money-put");
  });

  it("flags strikes below spot as in the money for calls and above spot as in the money for puts", () => {
    expect(classifyMoneyness(50_000, 60_000)).toBe("in-the-money-call");
    expect(classifyMoneyness(70_000, 60_000)).toBe("in-the-money-put");
  });
});

describe("spotAgeInSeconds", () => {
  it("measures how old the spot quote is and never goes negative", () => {
    expect(spotAgeInSeconds(boardOf([]), 11_000)).toBe(3);
    expect(spotAgeInSeconds(boardOf([]), 7_000)).toBe(0);
  });
});

describe("frozen board", () => {
  it("measures the age of the last valuation and calls the board frozen only beyond a minute", () => {
    expect(boardAgeInSeconds(boardOf([]), 13_400)).toBe(3);
    expect(boardAgeInSeconds(boardOf([]), 9_000)).toBe(0);
    expect(isBoardFrozenAt(boardOf([]), 10_000 + frozenBoardAfterMilliseconds)).toBe(false);
    expect(isBoardFrozenAt(boardOf([]), 10_001 + frozenBoardAfterMilliseconds)).toBe(true);
  });
});

describe("nearestStrikeToSpot", () => {
  it("finds the strike closest to the spot, which the inspector shows first", () => {
    const rows = buildStrikeRows(
      boardOf([
        { isCall: true, strike: 55_000, theoreticalValue: 6_200 },
        { isCall: true, strike: 61_000, theoreticalValue: 2_400 },
        { isCall: true, strike: 70_000, theoreticalValue: 300 },
      ]),
    );

    expect(nearestStrikeToSpot(rows, 60_000)).toBe(61_000);
  });

  it("has nothing to inspect on an empty chain", () => {
    expect(nearestStrikeToSpot([], 60_000)).toBeNull();
  });
});

describe("marketMidOf", () => {
  it("is the middle of a two-sided market and unknown otherwise", () => {
    const rows = buildStrikeRows(boardOf([{ isCall: true, strike: 60_000, theoreticalValue: 2_000 }]));
    const call = rows[0]?.call;

    expect(call && marketMidOf(call)).toBe(2_000);
    expect(call && marketMidOf({ ...call, AskPrice: Number.NaN })).toBeNaN();
  });
});

describe("trader conventions", () => {
  it("shows vega per volatility point and theta per day", () => {
    const [row] = buildStrikeRows(boardOf([{ isCall: true, strike: 60_000, theoreticalValue: 3_800 }]));

    expect(row?.call?.Vega).toBeCloseTo(0.1, 9);
    expect(row?.call?.Theta).toBeCloseTo(-5 / 365, 9);
    expect(row?.call?.Delta).toBe(0.5);
  });
});
