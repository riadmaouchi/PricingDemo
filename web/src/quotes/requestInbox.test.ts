import { quoteStream } from "./quoteStreams.testkit";
import {
  arrivedRequestsOf,
  clientLabelOf,
  expiringWithinMilliseconds,
  inboxOrder,
  inboxSearchTextOf,
  inboxSelectionOf,
  lifetimeLeftOf,
  matchesInboxSearch,
  noInboxSelection,
  priceAgainstTheMarketOf,
  selectedRequestOf,
  settledAtOf,
  settledTodayOf,
  startOfTheDayOf,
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

  it("dates a settled request by its last decision, or by its expiry when it has none", () => {
    const decided = (at: number) => ({ AtUnixMilliseconds: at, DecidedBy: "ada", Kind: "Traded" as const, Detail: "" });
    const stream = quoteStream({
      ExpiresAtUnixMilliseconds: now + 5_000,
      Decisions: [decided(now - 9_000), decided(now - 2_000)],
    });

    expect(settledAtOf(stream)).toBe(now - 2_000);
    expect(settledAtOf({ ...stream, Decisions: [] })).toBe(now + 5_000);
  });

  it("keeps in today's section the requests settled since the start of the day, never an open one", () => {
    const startOfToday = startOfTheDayOf(now);
    const settledAt = (at: number, status: "Accepted" | "Streaming") =>
      quoteStream({
        RequestId: `${status}-${at}`,
        Status: status,
        Decisions: [{ AtUnixMilliseconds: at, DecidedBy: "ada", Kind: "Requested", Detail: "" }],
      });
    const today = settledAt(startOfToday, "Accepted");
    const yesterday = settledAt(startOfToday - 1, "Accepted");
    const open = settledAt(startOfToday + 1_000, "Streaming");

    expect(new Date(startOfToday).getHours()).toBe(0);
    expect(startOfToday).toBeLessThanOrEqual(now);
    expect(now - startOfToday).toBeLessThan(86_400_000);
    expect(settledTodayOf([today, yesterday, open], now)).toEqual([today]);
  });

  it("finds a settled request by its client, its option or its status, every word, whatever the case or accents", () => {
    const stream = quoteStream({
      ClientId: "ef7d2480-1e00-4cc0",
      ClientName: "Acme Capital",
      UnderlyingSymbol: "BTC",
      ExpiryDate: "2026-12-25",
      Strike: "45000",
      Right: "Call",
      StrategyName: "Option",
    });
    const text = inboxSearchTextOf(stream, "Réglée");

    for (const query of ["acme", "ACME btc", "45000 call", "2026-12-25", "ef7d2480", "reglee", "  "]) {
      expect(matchesInboxSearch(text, query), query).toBe(true);
    }
    for (const query of ["eth", "acme put", "Expirée"]) {
      expect(matchesInboxSearch(text, query), query).toBe(false);
    }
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

  it("moves on to the most urgent open request once the selected one settles, so the next arrival is priced at once", () => {
    const passed = quoteStream({ RequestId: "passed", Status: "Rejected" });
    const arrived = quoteStream({ RequestId: "arrived", Status: "Streaming" });
    const selectedWhileOpen = inboxSelectionOf(quoteStream({ RequestId: "passed", Status: "Streaming" }));

    expect(selectedRequestOf([arrived, passed], selectedWhileOpen)?.RequestId).toBe("arrived");
    expect(selectedRequestOf([passed], selectedWhileOpen)?.RequestId).toBe("passed");
  });

  it("keeps a settled request the trader chose on purpose, and the first one shown when nothing is chosen", () => {
    const passed = quoteStream({ RequestId: "passed", Status: "Rejected" });
    const arrived = quoteStream({ RequestId: "arrived", Status: "Pulled" });

    expect(selectedRequestOf([arrived, passed], inboxSelectionOf(passed))?.RequestId).toBe("passed");
    expect(selectedRequestOf([arrived, passed], inboxSelectionOf(arrived))?.RequestId).toBe("arrived");
    expect(selectedRequestOf([passed, arrived], noInboxSelection)?.RequestId).toBe("arrived");
    expect(selectedRequestOf([passed], { requestId: "gone", isChosenSettled: true })?.RequestId).toBe("passed");
    expect(selectedRequestOf([], noInboxSelection)).toBeNull();
    expect(inboxSelectionOf(null)).toEqual(noInboxSelection);
  });
});
