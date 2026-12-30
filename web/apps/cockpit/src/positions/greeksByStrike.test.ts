import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { describe, expect, it } from "vitest";
import {
  gammaAlongTheSpotOf,
  gammaDangerOf,
  greekMapOf,
  type HeldOption,
  heldOptionsOf,
  mainSourcesOf,
} from "./greeksByStrike";
import type { DeskPosition } from "./positionMarks";

const held = (overrides: Partial<HeldOption> & { gamma?: number; vega?: number }): HeldOption => ({
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
  contracts: 1,
  units: 1,
  volatility: 0.5,
  forward: 60_000,
  spot: 60_000,
  yearsLeft: 7 / 365,
  greeks: { gamma: overrides.gamma ?? 0, vega: overrides.vega ?? 0, delta: 0, theta: 0 },
  ...overrides,
});

describe("greeks of the options held", () => {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      SpotPrice: 50_000,
      Forward: 50_100,
      Composition: { OptionIds: ["call", "put"], IsCall: [true, false], Strikes: [50_000, 45_000] },
      values: {
        Delta: [0.5, Number.NaN],
        Gamma: [0.0001, 0],
        Vega: [4_000, 0],
        Theta: [-36_500, 0],
        ModelVolatility: [0.6, 0.7],
      },
    }),
  );
  const position = (optionId: string, right: "Call" | "Put"): DeskPosition => ({
    optionId,
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: right === "Call" ? 50_000 : 45_000,
    right,
    netQuantity: -2,
    averageOpenPrice: 0,
    realizedProfitAndLoss: 0,
    tradeCount: 1,
    lastTradedAt: null,
  });

  it("are told in the units of a desk, and leave out what has no value", () => {
    if (!("board" in application)) {
      throw new Error("the test board was not applied");
    }
    const options = heldOptionsOf(
      [
        {
          underlyingSymbol: "BTC",
          expiryDate: "2026-12-25",
          positions: [position("call", "Call"), position("put", "Put"), position("unknown", "Call")],
          board: application.board,
        },
      ],
      Date.UTC(2026, 11, 24, 8),
    );

    expect(options).toHaveLength(1);
    expect(options[0]).toMatchObject({ strike: 50_000, contracts: -2, units: -2, volatility: 0.6, forward: 50_100 });
    expect(options[0]?.greeks.gamma).toBeCloseTo(-0.1, 12);
    expect(options[0]?.greeks.vega).toBeCloseTo(-80, 12);
    expect(options[0]?.greeks.delta).toBeCloseTo(-1, 12);
    expect(options[0]?.greeks.theta).toBeCloseTo(200, 12);
    expect(options[0]?.yearsLeft).toBeCloseTo(1 / 365, 12);
  });
});

describe("map of a greek", () => {
  const options = [
    held({ expiryDate: "2027-01-29", strike: 70_000, vega: 60, contracts: 3 }),
    held({ strike: 60_000, vega: -100, contracts: -5 }),
    held({ strike: 60_000, right: "Put", vega: -20, contracts: -1 }),
    held({ strike: 9_000, vega: 20, contracts: 2 }),
  ];

  it("crosses the strikes and the expiries held, with the contracts behind each figure", () => {
    const map = greekMapOf(options, "vega");

    expect(map.expiries).toEqual(["2026-12-25", "2027-01-29"]);
    expect(map.rows).toEqual([
      { strike: 9_000, cells: [{ value: 20, calls: 2, puts: 0 }, null], total: 20 },
      { strike: 60_000, cells: [{ value: -120, calls: -5, puts: -1 }, null], total: -120 },
      { strike: 70_000, cells: [null, { value: 60, calls: 3, puts: 0 }], total: 60 },
    ]);
    expect(map.totals).toEqual([-100, 60]);
    expect(map.total).toBe(-40);
    expect(map.largest).toBe(120);
  });

  it("names the largest sources first, as shares of everything held whatever its sign", () => {
    const sources = mainSourcesOf(greekMapOf(options, "vega"), 2);

    expect(sources).toEqual([
      { expiryDate: "2026-12-25", strike: 60_000, value: -120, share: 0.6 },
      { expiryDate: "2027-01-29", strike: 70_000, value: 60, share: 0.3 },
    ]);
    expect(mainSourcesOf(greekMapOf(options, "gamma"))).toEqual([]);
    expect(mainSourcesOf(greekMapOf([], "vega"))).toEqual([]);
  });
});

describe("gamma along the spot", () => {
  it("is, at the money, the change of delta for one percent of Black-Scholes", () => {
    const atTheSpot = gammaAlongTheSpotOf([held({ units: 10 })]).find((level) => level.spotMovePercent === 0);
    const deviation = 0.5 * Math.sqrt(7 / 365);

    expect(atTheSpot?.spot).toBe(60_000);
    expect(atTheSpot?.gamma).toBeCloseTo(
      (0.1 * Math.exp(-(deviation ** 2) / 8)) / Math.sqrt(2 * Math.PI) / deviation,
      10,
    );
  });

  it("is dangerous where a sold strike is near, and names its expiry", () => {
    const danger = gammaDangerOf([
      held({ strike: 54_000, units: -10, yearsLeft: 2 / 365 }),
      held({ strike: 60_000, units: 2, expiryDate: "2027-03-26", yearsLeft: 90 / 365 }),
    ]);

    expect(danger).toMatchObject({ spotMovePercent: -10, spot: 54_000, expiryDate: "2026-12-25" });
    expect(danger?.gamma).toBeLessThan(-0.5);
    expect(danger?.dollarsToHedge).toBeCloseTo(-(danger?.gamma ?? 0) * 54_000, 6);
  });

  it("is dangerous nowhere when every option was bought, once expired or without a book", () => {
    expect(gammaDangerOf([held({ units: 5 })])).toBeNull();
    expect(gammaDangerOf([held({ units: -5, yearsLeft: 0 })])).toBeNull();
    expect(gammaDangerOf([held({ units: -5, yearsLeft: -1 })])).toBeNull();
    expect(gammaDangerOf([])).toBeNull();
  });
});
