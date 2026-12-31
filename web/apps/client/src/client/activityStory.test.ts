import { describe, expect, it } from "vitest";
import { askAgainOf, storyEndOf } from "./activityStory";
import type { OwnRequest } from "./OwnTrades";

const leg: OwnRequest["legs"][number] = {
  optionId: "o1",
  underlyingSymbol: "ETH",
  expiryDate: "2026-12-25",
  strike: 3_000,
  right: "Put",
  ratio: 1,
  direction: "Buy",
};

const request = (overrides: Partial<OwnRequest>): OwnRequest => ({
  requestId: "r1",
  strategyName: "Put",
  underlyingSymbol: "ETH",
  legs: [leg],
  quantity: 1,
  requestedAt: "2026-12-17T09:00:00Z",
  settledAt: "2026-12-17T09:01:00Z",
  outcome: "Traded",
  tradeId: "t1",
  tradeSide: "Buy",
  tradePrice: 100,
  rejectionReason: null,
  ...overrides,
});

describe("story of a request", () => {
  it("ends traded, declined, cancelled or expired, anything else as settled", () => {
    const outcomes = ["Traded", "Rejected", "Cancelled", "Expired", "Unknown"] as OwnRequest["outcome"][];

    expect(outcomes.map((outcome) => storyEndOf({ outcome }))).toEqual([
      "traded",
      "declined",
      "cancelled",
      "expired",
      "settled",
    ]);
  });

  it("asks again for a single option until its expiry stops trading", () => {
    const beforeExpiry = Date.UTC(2026, 11, 25, 7, 59);

    expect(askAgainOf(request({}), beforeExpiry)).toEqual({
      optionId: "o1",
      underlyingSymbol: "ETH",
      expiryDate: "2026-12-25",
      strike: 3_000,
      right: "Put",
    });
    expect(askAgainOf(request({ legs: [{ ...leg, right: "Call" }] }), beforeExpiry)?.right).toBe("Call");
    expect(askAgainOf(request({}), Date.UTC(2026, 11, 25, 8, 0))).toBeNull();
    expect(askAgainOf(request({ legs: [leg, { ...leg, optionId: "o2" }] }), beforeExpiry)).toBeNull();
    expect(askAgainOf(request({ legs: [] }), beforeExpiry)).toBeNull();
  });
});
