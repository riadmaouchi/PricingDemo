import { describe, expect, it } from "vitest";
import type { MarketDataProvider } from "./providerCatalog";
import { compositeSpotOf, venueOptionQuotesLinesOf, venueSpotLinesOf } from "./spotIndex";
import type { VenueHealthMessage } from "./venueHealth";

const now = Date.UTC(2026, 10, 28, 9, 0, 30);

function venue(id: string, overrides: Partial<VenueHealthMessage> = {}): VenueHealthMessage {
  return {
    Venue: id,
    SpotPrice: 60_000,
    SpotQuotedAtUnixMilliseconds: now - 2_500,
    IsSpotFresh: true,
    OptionsQuotedAtUnixMilliseconds: now - 10_900,
    QuotedExpiries: 8,
    AreOptionsFresh: true,
    ...overrides,
  };
}

function provider(id: string): MarketDataProvider {
  return { id, name: `${id} venue`, website: `https://${id}.example` } as MarketDataProvider;
}

describe("the composite spot", () => {
  it("is the median of the fresh venue spots, the middle one when they are odd", () => {
    expect(
      compositeSpotOf([
        venue("binance", { SpotPrice: 60_030 }),
        venue("okx", { SpotPrice: 59_990 }),
        venue("kraken", { SpotPrice: 60_010 }),
      ]),
    ).toEqual({ price: 60_010, contributors: 3 });
  });

  it("averages the two middle spots when they are even", () => {
    expect(
      compositeSpotOf([
        venue("binance", { SpotPrice: 60_040 }),
        venue("okx", { SpotPrice: 59_980 }),
        venue("kraken", { SpotPrice: 60_000 }),
        venue("bybit", { SpotPrice: 60_020 }),
      ]),
    ).toEqual({ price: 60_010, contributors: 4 });
  });

  it("leaves out stale and unpriced venues, and is unknown without a fresh spot", () => {
    expect(
      compositeSpotOf([
        venue("binance", { SpotPrice: 61_000, IsSpotFresh: false }),
        venue("okx", { SpotPrice: 0 }),
        venue("kraken", { SpotPrice: 60_000 }),
      ]),
    ).toEqual({ price: 60_000, contributors: 1 });
    expect(compositeSpotOf([venue("binance", { IsSpotFresh: false })])).toBeNull();
    expect(compositeSpotOf([])).toBeNull();
  });
});

describe("the spot index lines", () => {
  it("give each venue its spot, age, gap to the composite in basis points and whether it contributes", () => {
    const lines = venueSpotLinesOf(
      [provider("binance"), provider("okx"), provider("kraken"), provider("coinbase")],
      [
        venue("binance", { SpotPrice: 60_060 }),
        venue("okx", { SpotPrice: 60_000 }),
        venue("kraken", { SpotPrice: 59_400, IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: now - 95_000 }),
        venue("coinbase", { SpotPrice: 0, SpotQuotedAtUnixMilliseconds: null }),
      ],
      now,
    );

    expect(lines).toEqual([
      {
        venue: "binance",
        name: "binance venue",
        website: "https://binance.example",
        spotPrice: 60_060,
        ageInSeconds: 2,
        gapInBasisPoints: expect.closeTo((30 / 60_030) * 10_000, 9),
        state: "contributes",
      },
      expect.objectContaining({
        venue: "okx",
        spotPrice: 60_000,
        gapInBasisPoints: expect.closeTo((-30 / 60_030) * 10_000, 9),
        state: "contributes",
      }),
      expect.objectContaining({ venue: "kraken", spotPrice: 59_400, ageInSeconds: 95, state: "stale" }),
      expect.objectContaining({
        venue: "coinbase",
        spotPrice: null,
        ageInSeconds: null,
        gapInBasisPoints: null,
        state: "silent",
      }),
    ]);
    expect(lines[2]?.gapInBasisPoints).toBeCloseTo((-630 / 60_030) * 10_000, 9);
  });

  it("show a venue the engine never heard of as silent, and no gap without a composite", () => {
    expect(venueSpotLinesOf([provider("bitstamp")], [venue("binance", { IsSpotFresh: false })], now)).toEqual([
      {
        venue: "bitstamp",
        name: "bitstamp venue",
        website: "https://bitstamp.example",
        spotPrice: null,
        ageInSeconds: null,
        gapInBasisPoints: null,
        state: "silent",
      },
    ]);
    expect(venueSpotLinesOf([provider("binance")], [venue("binance", { IsSpotFresh: false })], now)[0]).toMatchObject({
      spotPrice: 60_000,
      gapInBasisPoints: null,
      state: "stale",
    });
  });

  it("never report a negative age when the venue clock runs ahead", () => {
    expect(
      venueSpotLinesOf([provider("okx")], [venue("okx", { SpotQuotedAtUnixMilliseconds: now + 4_000 })], now)[0]
        ?.ageInSeconds,
    ).toBe(0);
  });
});

describe("the option quotes lines", () => {
  it("count the quoted expiries per venue and tell fresh, stale and silent venues apart", () => {
    expect(
      venueOptionQuotesLinesOf(
        [provider("deribit"), provider("okx"), provider("bybit"), provider("binance")],
        [
          venue("deribit"),
          venue("okx", { AreOptionsFresh: false, QuotedExpiries: 3, OptionsQuotedAtUnixMilliseconds: now - 150_000 }),
          venue("bybit", { OptionsQuotedAtUnixMilliseconds: null, QuotedExpiries: 0 }),
        ],
        now,
      ),
    ).toEqual([
      { venue: "deribit", name: "deribit venue", quotedExpiries: 8, ageInSeconds: 10, state: "fresh" },
      { venue: "okx", name: "okx venue", quotedExpiries: 3, ageInSeconds: 150, state: "stale" },
      { venue: "bybit", name: "bybit venue", quotedExpiries: 0, ageInSeconds: null, state: "none" },
      { venue: "binance", name: "binance venue", quotedExpiries: 0, ageInSeconds: null, state: "none" },
    ]);
  });
});
