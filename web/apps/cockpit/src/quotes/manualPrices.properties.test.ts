import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import * as fc from "fast-check";
import { handleMovedBy } from "./priceHandles";
import { priceShortcuts, shortcutPricesOf } from "./priceShortcuts";
import { asTyped, onTheTickOf, typedPriceOf, type UnitConversion } from "./quoteUnits";
import { priceAtVolatility, volatilityAtPrice } from "./volatilityPricing";

const tickSizes = fc.constantFrom("0.0001", "0.001", "0.01", "0.05", "0.5", "1", "5", "10");
const sides = fc.constantFrom("bid" as const, "ask" as const);
const languages = fc.constantFrom("fr" as const, "en" as const);
const numbersOfTicks = fc.integer({ min: 1, max: 20_000 });
const inFigures = (text: string) => Number(text.replace(",", "."));

const conversionAt = (tick: number): UnitConversion => ({ known: null, spot: 60_000, tick, isSigned: false });

describe("prices a trader sets by hand", () => {
  it("are rounded to the tick on the side of the desk, by less than one tick", () => {
    fc.assert(
      fc.property(sides, fc.double({ min: 0.001, max: 50_000, noNaN: true }), tickSizes, (side, price, tickSize) => {
        const tick = Number(tickSize);
        const givenAway =
          side === "bid" ? price - onTheTickOf(side, price, tick) : onTheTickOf(side, price, tick) - price;

        expect(givenAway).toBeGreaterThanOrEqual(-tick * 1e-3);
        expect(givenAway).toBeLessThan(tick * 1.001);
      }),
    );
  });

  it("come back unchanged when the price shown is typed again", () => {
    fc.assert(
      fc.property(sides, numbersOfTicks, tickSizes, languages, (side, ticks, tickSize, language) => {
        const conversion = conversionAt(Number(tickSize));
        const price = onTheTickOf(side, ticks * conversion.tick, conversion.tick);
        const shown = asTyped(conversion, price, "dollars", language);

        expect(typedPriceOf(conversion, side, shown, "dollars", language)).toBe(price);
      }),
    );
  });

  it("never cross the desk fair through a shortcut, whatever the screen shows", () => {
    const screens = fc.option(fc.integer({ min: 1, max: 40_000 }));

    fc.assert(
      fc.property(
        fc.record({ fairInTicks: fc.double({ min: 0.1, max: 30_000, noNaN: true }), bid: screens, ask: screens }),
        tickSizes,
        fc.integer({ min: 0, max: 50 }),
        fc.constantFrom(...priceShortcuts),
        languages,
        ({ fairInTicks, bid, ask }, tickSize, halfSpread, shortcut, language) => {
          const tick = Number(tickSize);
          const wire = (ticks: number | null) => (ticks === null ? null : (ticks * tick).toFixed(4));
          const stream = quoteStream({
            TickSize: tickSize,
            TheoreticalValue: fairInTicks * tick,
            ScreenBid: wire(bid),
            ScreenAsk: wire(ask),
            HalfSpreadInTicks: halfSpread,
          });
          const prices = shortcutPricesOf(stream, shortcut, language);

          expect(prices).not.toBeNull();
          expect(inFigures(prices?.bid || "0")).toBeLessThanOrEqual((fairInTicks + 1e-3) * tick);
          expect(inFigures(prices?.ask ?? "")).toBeGreaterThanOrEqual((fairInTicks - 1e-3) * tick);
        },
      ),
    );
  });

  it("keep the bid under the ask whatever the moves of the two handles", () => {
    const moves = fc.array(fc.tuple(sides, fc.integer({ min: -200, max: 200 })), { maxLength: 20 });

    fc.assert(
      fc.property(
        numbersOfTicks,
        fc.integer({ min: 1, max: 100 }),
        tickSizes,
        moves,
        (bidTicks, gap, tickSize, moved) => {
          const tick = Number(tickSize);
          const start = {
            bid: onTheTickOf("bid", bidTicks * tick, tick),
            ask: onTheTickOf("ask", (bidTicks + gap) * tick, tick),
          };
          const end = moved.reduce<{ bid: number | null; ask: number | null }>(
            (prices, [side, steps]) => handleMovedBy(side, steps, tick, prices),
            start,
          );

          expect((end.ask ?? 0) - (end.bid ?? 0)).toBeGreaterThan(tick * 0.999);
        },
      ),
    );
  });

  it("are the same price in dollars and in volatility", () => {
    const known = fc
      .record({
        volatilityInPoints: fc.integer({ min: 20, max: 150 }),
        moneynessInPercent: fc.integer({ min: -10, max: 10 }),
        days: fc.integer({ min: 7, max: 365 }),
      })
      .map(({ volatilityInPoints, moneynessInPercent, days }) => ({
        value: 5_000,
        volatility: volatilityInPoints / 100,
        vega: 60_000 * Math.sqrt(days / 365) * 0.39,
        vegaVolatility: volatilityInPoints / 100,
        forward: 60_000,
        strike: 60_000 * (1 + moneynessInPercent / 100),
        yearsToExpiry: days / 365,
      }));

    fc.assert(
      fc.property(known, fc.integer({ min: -5, max: 50 }), (option, moveInPoints) => {
        const volatility = option.volatility + moveInPoints / 100;
        const price = priceAtVolatility(option, volatility);
        fc.pre(price !== null && price > 1);

        expect(volatilityAtPrice(option, price)).toBeCloseTo(volatility, 6);
      }),
    );
  });
});
