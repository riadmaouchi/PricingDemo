import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { describe, expect, it } from "vitest";
import { daysToExpiryOf, marketContextOf } from "./marketContext";

const now = Date.UTC(2026, 11, 20, 10, 0, 0);

function boardOf(overrides: Parameters<typeof traderBoardMessage>[0]): TraderBoard {
  const application = applyTraderBoardMessage(null, traderBoardMessage(overrides));
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

describe("market context of the chain a client trades", () => {
  it("reads the spot, the forward, the volatility of the model and the days left to the expiry", () => {
    const board = boardOf({
      UnderlyingSymbol: "BTC",
      ExpiryDate: "2026-12-25",
      SpotPrice: 47_000,
      Forward: 47_050,
      ModelVolatility: 0.53,
    });

    expect(marketContextOf(board, now)).toEqual({
      underlyingSymbol: "BTC",
      spot: 47_000,
      forward: 47_050,
      volatility: 0.53,
      daysToExpiry: 5,
    });
  });

  it("leaves out what the engine could not value", () => {
    const board = boardOf({ SpotPrice: Number.NaN, Forward: 0, ModelVolatility: -1, ExpiryDate: "soon" });

    expect(marketContextOf(board, now)).toMatchObject({
      spot: null,
      forward: null,
      volatility: null,
      daysToExpiry: null,
    });
  });

  it("counts the days to the expiry at 08:00 UTC, never below zero", () => {
    expect(daysToExpiryOf("2026-12-21", now)).toBe(1);
    expect(daysToExpiryOf("2026-12-20", now)).toBe(0);
    expect(daysToExpiryOf("2026-12-20", Date.UTC(2026, 11, 20, 7, 0, 0))).toBe(1);
  });
});
