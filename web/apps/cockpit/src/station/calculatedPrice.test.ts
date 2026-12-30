import type { OptionSideValues } from "@pricing/desk-kit/chains/strikeRows";
import { optionMeasures } from "@pricing/desk-kit/chains/traderBoard";
import { calculatedPriceOf } from "./calculatedPrice";

const valuesOf = (values: Partial<OptionSideValues>) =>
  ({ ...Object.fromEntries(optionMeasures.map((measure) => [measure, Number.NaN])), ...values }) as OptionSideValues;

describe("price of the calculator", () => {
  it("sets the bid and the ask around the fair value of the desk rounded to the tick", () => {
    expect(
      calculatedPriceOf(
        valuesOf({
          DeskFairValue: 101.2,
          TheoreticalValue: 90,
          TickSize: 5,
          DeskVolatility: 0.6,
          ModelVolatility: 0.5,
        }),
        2,
      ),
    ).toEqual({ fair: 101.2, volatility: 0.6, bid: 90, ask: 110, tickSize: 5 });
  });

  it("falls back on the market value and volatility without a mark of the desk", () => {
    expect(calculatedPriceOf(valuesOf({ TheoreticalValue: 100, TickSize: 5, ModelVolatility: 0.5 }), 1)).toMatchObject({
      fair: 100,
      volatility: 0.5,
      bid: 95,
      ask: 105,
    });
  });

  it("gives no bid at or below zero, and no binary noise", () => {
    expect(calculatedPriceOf(valuesOf({ TheoreticalValue: 5, TickSize: 5 }), 1)?.bid).toBeNull();
    expect(calculatedPriceOf(valuesOf({ TheoreticalValue: 0, TickSize: 5 }), 1)).toMatchObject({ bid: null, ask: 5 });
    expect(calculatedPriceOf(valuesOf({ TheoreticalValue: 0.2, TickSize: 0.1 }), 1)?.ask).toBe(0.3);
  });

  it("gives nothing without a value or a tick", () => {
    expect(calculatedPriceOf(valuesOf({ TickSize: 5 }), 1)).toBeNull();
    expect(calculatedPriceOf(valuesOf({ TheoreticalValue: 100 }), 1)).toBeNull();
    expect(calculatedPriceOf(valuesOf({ TheoreticalValue: 100, TickSize: 0 }), 1)).toBeNull();
  });
});
