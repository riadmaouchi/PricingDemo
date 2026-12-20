import { quoteStream } from "./quoteStreams.testkit";
import {
  arrivedRequestsOf,
  clientLabelOf,
  expiringWithinMilliseconds,
  inboxOrder,
  inboxSectionsOf,
  lifetimeLeftOf,
  priceAgainstTheMarketOf,
  startsTheSettledSection,
  timeLeftInSeconds,
  titleWithUnseen,
  urgencyOf,
} from "./requestInbox";

const now = 1_800_000_000_000;

describe("request inbox", () => {
  it("tells how much of its life an open request has left, nothing once settled or without its request time", () => {
    const requested = {
      AtUnixMilliseconds: now - 30_000,
      DecidedBy: "client-1",
      Kind: "Requested" as const,
      Detail: "",
    };
    const open = quoteStream({ ExpiresAtUnixMilliseconds: now + 90_000, Decisions: [requested] });

    expect(lifetimeLeftOf(open, now)).toBe(0.75);
    expect(lifetimeLeftOf(open, now - 30_000)).toBe(1);
    expect(lifetimeLeftOf(open, now - 60_000)).toBe(1);
    expect(lifetimeLeftOf(open, now + 120_000)).toBe(0);
    expect(lifetimeLeftOf({ ...open, Status: "Accepted" }, now)).toBe(0);
    expect(lifetimeLeftOf({ ...open, Decisions: [] }, now)).toBe(0);
    expect(lifetimeLeftOf({ ...open, Decisions: [{ ...requested, AtUnixMilliseconds: now + 90_000 }] }, now)).toBe(0);
  });

  it("splits the inbox into requests to answer and settled ones, and marks where the settled ones start", () => {
    const open = quoteStream({ RequestId: "open" });
    const pulled = quoteStream({ RequestId: "pulled", Status: "Pulled" });
    const traded = quoteStream({ RequestId: "traded", Status: "Accepted" });
    const expired = quoteStream({ RequestId: "expired", Status: "Expired" });
    const ordered = [open, pulled, traded, expired];

    const sections = inboxSectionsOf(ordered);

    expect(sections.open.map((stream) => stream.RequestId)).toEqual(["open", "pulled"]);
    expect(sections.settled.map((stream) => stream.RequestId)).toEqual(["traded", "expired"]);
    expect(ordered.map((_, index) => startsTheSettledSection(ordered, index))).toEqual([false, false, true, false]);
    expect(startsTheSettledSection([traded], 0)).toBe(true);
    expect(startsTheSettledSection([open], 0)).toBe(false);
    expect(startsTheSettledSection([], 0)).toBe(false);
  });

  it("names a client by the name it signed in with, or by the start of its identifier", () => {
    expect(clientLabelOf(quoteStream({ ClientId: "ef7d2480-1e00-4cc0", ClientName: "Acme Capital" }))).toBe(
      "Acme Capital",
    );
    expect(clientLabelOf(quoteStream({ ClientId: "ef7d2480-1e00-4cc0", ClientName: "  " }))).toBe("ef7d2480");
    expect(clientLabelOf(quoteStream({ ClientId: "ef7d2480-1e00-4cc0", ClientName: null }))).toBe("ef7d2480");
  });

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
