import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { describe, expect, it } from "vitest";
import { notionalOf, openRequestsIn } from "./openRequestOrder";

const now = 1_800_000_000_000;
const request = (RequestId: string, secondsLeft: number, overrides: Partial<QuoteStreamMessage> = {}) =>
  quoteStream({ RequestId, ExpiresAtUnixMilliseconds: now + secondsLeft * 1_000, ...overrides });
const leg = (Strike: string, Ratio: number): QuoteStreamMessage["Legs"][number] => ({
  OptionId: Strike,
  Strike,
  Ratio,
  Right: "Call",
  Direction: "Buy",
  ExpiryDate: null,
});

const small = request("small", 90, { ClientName: "Zenith", Quantity: "1", Legs: [leg("60000", 1)] });
const large = request("large", 60, { ClientName: "Atlas", Quantity: "5", Legs: [leg("60000", 1)] });
const urgent = request("urgent", 10, { ClientName: "Zenith", Quantity: "1", Legs: [leg("60000", 1)] });
const names = (streams: readonly QuoteStreamMessage[]) => streams.map((stream) => stream.RequestId);

describe("order of the open requests", () => {
  it("puts first the one that ends first, the largest, or keeps each client together", () => {
    const streams = [small, large, urgent];

    expect(names(openRequestsIn("urgency", streams))).toEqual(["urgent", "large", "small"]);
    expect(names(openRequestsIn("size", streams))).toEqual(["large", "urgent", "small"]);
    expect(names(openRequestsIn("client", streams))).toEqual(["large", "urgent", "small"]);
    expect(names(openRequestsIn("client", [small, urgent]))).toEqual(["urgent", "small"]);
    expect(names(streams)).toEqual(["small", "large", "urgent"]);
  });

  it("measures the size in dollars of underlying, so that contracts of two underlyings compare", () => {
    expect(notionalOf(request("spread", 60, { Quantity: "2", Legs: [leg("60000", 1), leg("70000", 2)] }))).toBe(
      400_000,
    );
    expect(notionalOf(request("index", 60, { UnderlyingSymbol: "SPX", Quantity: "2", Legs: [leg("6000", 1)] }))).toBe(
      1_200_000,
    );
  });
});
