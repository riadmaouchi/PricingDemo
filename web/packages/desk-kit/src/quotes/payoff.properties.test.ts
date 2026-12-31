import * as fc from "fast-check";
import { type PayoffLeg, payoffAtExpiry, payoffSummaryOf } from "./payoff";
import { chanceOfGain, gainAhead, type PayoffMarket } from "./payoffAhead";

const strikes = fc.integer({ min: 1, max: 2_000 }).map((step) => step * 100);
const legs: fc.Arbitrary<PayoffLeg[]> = fc.array(
  fc.record({
    strike: strikes,
    right: fc.constantFrom("Call" as const, "Put" as const),
    ratio: fc.integer({ min: 1, max: 3 }),
    direction: fc.constantFrom("Buy" as const, "Sell" as const),
  }),
  { minLength: 1, maxLength: 4 },
);
const premiums = fc.integer({ min: -20_000, max: 20_000 });
const spots = fc.integer({ min: 0, max: 400_000 });
const quantities = fc.integer({ min: 1, max: 50 });

const markets: fc.Arbitrary<PayoffMarket> = fc
  .record({
    spot: fc.integer({ min: 10_000, max: 200_000 }),
    carryInPercent: fc.integer({ min: -10, max: 10 }),
    days: fc.integer({ min: 1, max: 365 }),
    volatilityInPoints: fc.integer({ min: 10, max: 150 }),
  })
  .map(({ spot, carryInPercent, days, volatilityInPoints }) => ({
    spot,
    forward: spot * Math.exp((carryInPercent / 100) * (days / 365)),
    yearsToExpiry: days / 365,
    smile: [{ strike: spot, volatility: volatilityInPoints / 100 }],
  }));

const today = (market: PayoffMarket) => ({ spot: market.spot, yearsAhead: 0, volatilityShift: 0 });
const opposite = (leg: PayoffLeg): PayoffLeg => ({ ...leg, direction: leg.direction === "Buy" ? "Sell" : "Buy" });

describe("payoff of any package", () => {
  it("never leaves the largest gain and the largest loss it announces", () => {
    fc.assert(
      fc.property(legs, premiums, quantities, spots, (held, premium, quantity, spot) => {
        const { maxGain, maxLoss } = payoffSummaryOf(held, premium, quantity);
        const gain = payoffAtExpiry(held, premium, quantity, spot);

        expect(gain).toBeLessThanOrEqual(maxGain ?? Number.POSITIVE_INFINITY);
        expect(gain).toBeGreaterThanOrEqual(maxLoss ?? Number.NEGATIVE_INFINITY);
      }),
    );
  });

  it("is worth nothing at each of its breakevens, to the cent they are rounded to", () => {
    fc.assert(
      fc.property(legs, premiums, (held, premium) => {
        const steepest = held.reduce((slope, leg) => slope + leg.ratio, 0);

        for (const breakeven of payoffSummaryOf(held, premium, 1).breakevens) {
          expect(Math.abs(payoffAtExpiry(held, premium, 1, breakeven))).toBeLessThanOrEqual(steepest * 0.0051);
        }
      }),
    );
  });

  it("never changes sign between two spots without a breakeven in between", () => {
    fc.assert(
      fc.property(legs, premiums, spots, spots, (held, premium, oneSpot, anotherSpot) => {
        const [low, high] = [Math.min(oneSpot, anotherSpot), Math.max(oneSpot, anotherSpot)];
        const crosses = payoffAtExpiry(held, premium, 1, low) * payoffAtExpiry(held, premium, 1, high) < 0;
        const { breakevens } = payoffSummaryOf(held, premium, 1);

        expect(!crosses || breakevens.some((spot) => spot >= low - 0.01 && spot <= high + 0.01)).toBe(true);
      }),
    );
  });

  it("is lost by the one who sells what the other wins by buying", () => {
    fc.assert(
      fc.property(legs, premiums, spots, (held, premium, spot) => {
        const sold = payoffAtExpiry(held.map(opposite), -premium, 1, spot);

        expect(sold + payoffAtExpiry(held, premium, 1, spot)).toBeCloseTo(0, 6);
      }),
    );
  });
});

describe("value of a package before its expiry", () => {
  it("keeps a call and a put of the same strike apart by the discounted forward", () => {
    fc.assert(
      fc.property(markets, strikes, (market, strike) => {
        const synthetic: PayoffLeg[] = [
          { strike, right: "Call", ratio: 1, direction: "Buy" },
          { strike, right: "Put", ratio: 1, direction: "Sell" },
        ];
        const discount = market.spot / market.forward;

        expect(gainAhead(synthetic, 0, 1, market, today(market))).toBeCloseTo(market.spot - strike * discount, 4);
      }),
    );
  });

  it("never makes an option cheaper when the volatility rises", () => {
    const rises = fc.integer({ min: 1, max: 50 });

    fc.assert(
      fc.property(
        markets,
        strikes,
        fc.constantFrom("Call" as const, "Put" as const),
        rises,
        (market, strike, right, rise) => {
          const option: PayoffLeg[] = [{ strike, right, ratio: 1, direction: "Buy" }];
          const now = gainAhead(option, 0, 1, market, today(market));
          const later = gainAhead(option, 0, 1, market, { ...today(market), volatilityShift: rise / 100 });

          expect(later).toBeGreaterThanOrEqual(now - market.spot * 1e-6);
        },
      ),
    );
  });

  it("gives a chance of gain between none and certain, shared with the one who sells", () => {
    fc.assert(
      fc.property(legs, premiums, markets, (held, premium, market) => {
        const { breakevens } = payoffSummaryOf(held, premium, 1);
        const bought = chanceOfGain(held, premium, breakevens, market);
        const sold = chanceOfGain(held.map(opposite), -premium, breakevens, market);

        expect(bought).toBeGreaterThanOrEqual(-1e-6);
        expect(bought + sold).toBeLessThanOrEqual(1 + 1e-6);
      }),
    );
  });
});
