import { quoteStream } from "./quoteStreams.testkit";
import {
  arrivedRequestsOf,
  expiringWithinMilliseconds,
  inboxOrder,
  priceAgainstTheMarketOf,
  timeLeftInSeconds,
  titleWithUnseen,
  urgencyOf,
} from "./requestInbox";

const now = 1_800_000_000_000;

describe("request inbox", () => {
  it("puts open requests first, the one expiring soonest on top, then settled ones, latest first", () => {
    const later = quoteStream({ RequestId: "later", ExpiresAtUnixMilliseconds: now + 90_000 });
    const sooner = quoteStream({ RequestId: "sooner", ExpiresAtUnixMilliseconds: now + 10_000 });
    const pulled = quoteStream({ RequestId: "pulled", Status: "Pulled", ExpiresAtUnixMilliseconds: now + 30_000 });
    const oldTrade = quoteStream({ RequestId: "old", Status: "Accepted", ExpiresAtUnixMilliseconds: now - 90_000 });
    const recentTrade = quoteStream({
      RequestId: "recent",
      Status: "Accepted",
      ExpiresAtUnixMilliseconds: now - 10_000,
    });

    expect(inboxOrder([oldTrade, later, recentTrade, sooner, pulled]).map((stream) => stream.RequestId)).toEqual([
      "sooner",
      "pulled",
      "later",
      "recent",
      "old",
    ]);
  });

  it("counts the seconds left and calls a request expiring in its last seconds", () => {
    const stream = quoteStream({ ExpiresAtUnixMilliseconds: now + 12_300 });

    expect(timeLeftInSeconds(stream, now)).toBe(13);
    expect(timeLeftInSeconds(stream, now + 60_000)).toBe(0);
    expect(urgencyOf(stream, now)).toBe("expiring");
    const atTheLimit = quoteStream({ ExpiresAtUnixMilliseconds: now + expiringWithinMilliseconds });
    expect(urgencyOf(atTheLimit, now)).toBe("expiring");
    expect(urgencyOf(atTheLimit, now - 1)).toBe("open");
    expect(urgencyOf(quoteStream({ Status: "Accepted", ExpiresAtUnixMilliseconds: now + 12_300 }), now)).toBe(
      "settled",
    );
  });

  it("measures my price in ticks against the desk fair and against the market", () => {
    const priced = quoteStream({
      Bid: "3590",
      Ask: "3615",
      ScreenBid: "3595",
      ScreenAsk: "3625",
      TheoreticalValue: 3_601,
      TickSize: "5",
    });

    expect(priceAgainstTheMarketOf(priced)).toEqual({
      bidEdgeInTicks: 2.2,
      askEdgeInTicks: 2.8,
      bidAgainstScreenInTicks: -1,
      askAgainstScreenInTicks: 2,
      isThroughTheMarket: false,
    });
  });

  it("warns when my price crosses the market, and says nothing it cannot measure", () => {
    expect(
      priceAgainstTheMarketOf(quoteStream({ Bid: "3630", Ask: "3640", ScreenBid: "3595", ScreenAsk: "3625" }))
        .isThroughTheMarket,
    ).toBe(true);
    expect(
      priceAgainstTheMarketOf(quoteStream({ Bid: "3580", Ask: "3590", ScreenBid: "3595", ScreenAsk: "3625" }))
        .isThroughTheMarket,
    ).toBe(true);
    expect(
      priceAgainstTheMarketOf(
        quoteStream({ Bid: null, Ask: null, ScreenBid: null, ScreenAsk: null, TheoreticalValue: 0 }),
      ),
    ).toEqual({
      bidEdgeInTicks: null,
      askEdgeInTicks: null,
      bidAgainstScreenInTicks: null,
      askAgainstScreenInTicks: null,
      isThroughTheMarket: false,
    });
    expect(priceAgainstTheMarketOf(quoteStream({ TickSize: "0" })).bidEdgeInTicks).toBeNull();
  });

  it("tells which open requests arrived since the inbox last looked, never a settled one", () => {
    const known = new Set(["seen"]);
    const arrived = arrivedRequestsOf(known, [
      quoteStream({ RequestId: "seen" }),
      quoteStream({ RequestId: "new" }),
      quoteStream({ RequestId: "settled", Status: "Accepted" }),
    ]);

    expect(arrived.map((stream) => stream.RequestId)).toEqual(["new"]);
  });

  it("counts the requests not seen yet in the title of the page", () => {
    expect(titleWithUnseen("Pricing Desk", 2)).toBe("(2) Pricing Desk");
    expect(titleWithUnseen("(2) Pricing Desk", 3)).toBe("(3) Pricing Desk");
    expect(titleWithUnseen("(3) Pricing Desk", 0)).toBe("Pricing Desk");
  });
});
