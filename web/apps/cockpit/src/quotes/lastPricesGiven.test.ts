import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import {
  lastPricesGivenOn,
  pricesShown,
  type RequestPricedBefore,
  readRequestsOfTheClient,
  requestsOfTheClientPath,
} from "./lastPricesGiven";

const legOf = (optionId: string, direction = "Buy", ratio = 1) => ({ optionId, ratio, direction });

const before = (changes: Partial<RequestPricedBefore> = {}): RequestPricedBefore => ({
  requestId: "before",
  legs: [legOf("near")],
  quantity: 10,
  settledAt: "2026-12-20T08:00:00Z",
  outcome: "Cancelled",
  tradeSide: null,
  tradePrice: null,
  lastBid: 3_030,
  lastAsk: 3_050,
  ...changes,
});

const wireLeg = (OptionId: string, Direction: "Buy" | "Sell" = "Buy", Ratio = 1) => ({
  OptionId,
  Strike: "60000",
  Right: "Call" as const,
  Ratio,
  Direction,
  ExpiryDate: "2026-12-25",
});

const request = quoteStream({ RequestId: "now", Legs: [wireLeg("near")] });
const spread = quoteStream({ RequestId: "now", Legs: [wireLeg("near"), wireLeg("far", "Sell", 2)] });

describe("the last prices given to a client on the option it asks for", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("are the prices last shown on that option, the newest first, three at most", () => {
    const days = [18, 21, 19, 20].map((day) =>
      before({ requestId: `${day}`, settledAt: `2026-12-${day}T08:00:00Z`, lastBid: day }),
    );

    const given = lastPricesGivenOn(request, days);

    expect(given.map((price) => price.bid)).toEqual([21, 20, 19]);
    expect(given).toHaveLength(pricesShown);
    expect(given[0]).toEqual({
      requestId: "21",
      settledAt: Date.parse("2026-12-21T08:00:00Z"),
      quantity: 10,
      bid: 21,
      ask: 3_050,
      outcome: "cancelled",
    });
  });

  it("leave out another option, the request itself and a request that ended without a price", () => {
    expect(
      lastPricesGivenOn(request, [
        before({ legs: [legOf("far")] }),
        before({ requestId: "now" }),
        before({ lastBid: null, lastAsk: null }),
      ]),
    ).toEqual([]);
  });

  it("are those of the same package, whatever the order of its options, never of its opposite nor of one leg", () => {
    const same = before({ requestId: "same", legs: [legOf("far", "Sell", 2), legOf("near")] });

    const given = lastPricesGivenOn(spread, [
      same,
      before({ requestId: "opposite", legs: [legOf("near", "Sell"), legOf("far", "Buy", 2)] }),
      before({ requestId: "ratio", legs: [legOf("near"), legOf("far", "Sell")] }),
      before({ requestId: "one leg" }),
    ]);

    expect(given.map((price) => price.requestId)).toEqual(["same"]);
  });

  it.each([
    ["Traded", "Buy", "bought"],
    ["Traded", "Sell", "sold"],
    ["Expired", null, "expired"],
    ["Rejected", null, "rejected"],
  ] as const)("say how a request %s %s ended", (outcome, tradeSide, told) => {
    expect(lastPricesGivenOn(request, [before({ outcome, tradeSide, tradePrice: 3_050 })])[0]?.outcome).toBe(told);
  });

  it("give the price traded, on its side alone, for a request archived before the prices shown were kept", () => {
    const archived = { outcome: "Traded", tradePrice: 3_040, lastBid: null, lastAsk: null } as const;

    const [bought] = lastPricesGivenOn(request, [before({ ...archived, tradeSide: "Buy" })]);
    const [sold] = lastPricesGivenOn(request, [before({ ...archived, tradeSide: "Sell" })]);

    expect([bought?.bid, bought?.ask]).toEqual([null, 3_040]);
    expect([sold?.bid, sold?.ask]).toEqual([3_040, null]);
  });

  it("are read from the history of that client on that underlying", async () => {
    const read = vi.fn(async () => Response.json([before()]));
    vi.stubGlobal("fetch", read);

    expect(await readRequestsOfTheClient("client/1", "BTC")).toEqual([before()]);
    expect(read).toHaveBeenCalledWith(requestsOfTheClientPath("client/1", "BTC"), expect.anything());
    expect(requestsOfTheClientPath("client/1", "BTC")).toBe(
      "/api/request-history?clientId=client%2F1&underlyingSymbol=BTC&limit=200",
    );
  });
});
