import type { DeskStressMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { estimatedChainsOf, stressScopeOf } from "./deskStress";

const stress: DeskStressMessage = {
  MeasuredAtUnixMilliseconds: 0,
  SpotMovesInPercent: [-10, 10],
  VolatilityMovesInPoints: [0, 5],
  Underlyings: [
    { UnderlyingSymbol: "BTC", ProfitAndLoss: [1, 2, -3, 4], EstimatedExpiries: ["9999-12-31"], WorstMove: 2 },
    { UnderlyingSymbol: "ETH", ProfitAndLoss: [1], EstimatedExpiries: ["2027-01-29"], WorstMove: 9 },
  ],
  DeskProfitAndLoss: [-5, 6, 7, 8],
  WorstMove: 0,
};

describe("scope of the stress scenarios", () => {
  it("lays the moves out by volatility then spot, with the worst one the server found", () => {
    const scope = stressScopeOf(stress, "BTC");

    expect(scope.rows.map((row) => [row.volatilityMoveInPoints, row.moves.map((move) => move.profitAndLoss)])).toEqual([
      [0, [1, 2]],
      [5, [-3, 4]],
    ]);
    expect(scope.worst).toEqual({ spotMoveInPercent: -10, volatilityMoveInPoints: 5, profitAndLoss: -3 });
  });

  it("reads the whole desk without an underlying or for one it does not hold", () => {
    const worst = { spotMoveInPercent: -10, volatilityMoveInPoints: 0, profitAndLoss: -5 };
    expect(stressScopeOf(stress, null).worst).toEqual(worst);
    expect(stressScopeOf(stress, "SOL").worst).toEqual(worst);
    expect(stressScopeOf({ ...stress, WorstMove: null }, null).worst).toBeNull();
  });

  it("leaves what the server did not send unknown", () => {
    const scope = stressScopeOf(stress, "ETH");

    expect(scope.rows[1]?.moves[1]?.profitAndLoss).toBeNaN();
    expect(scope.worst).toBeNull();
  });

  it("names the estimated chains of the scope, a hedge having no expiry", () => {
    expect(estimatedChainsOf(stress, null)).toEqual([
      { underlyingSymbol: "BTC", expiryDate: null },
      { underlyingSymbol: "ETH", expiryDate: "2027-01-29" },
    ]);
    expect(estimatedChainsOf(stress, "ETH")).toEqual([{ underlyingSymbol: "ETH", expiryDate: "2027-01-29" }]);
  });
});
