import type { DeskQuotingMessage, HeldDeskMarksMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { describe, expect, it } from "vitest";
import type { SettledRequest } from "../analysis/settledRequests";
import type { DeskPosition } from "../positions/positionMarks";
import { marksEndingSoonInMilliseconds, type TakingOverReadings, takingOverOf } from "./takingOver";

const hour = 3_600_000;
const now = Date.UTC(2026, 11, 3, 10);
const since = now - 16 * hour;
const at = (instant: number) => new Date(instant).toISOString();

const desk = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  Exposure: ["BTC", "ETH", "SOL"].map((symbol, index) => ({
    UnderlyingSymbol: symbol,
    DollarDelta: String((index + 1) * 100),
    VegaPerVolatilityPoint: "0",
  })),
  NetVegaPerVolatilityPoint: "90",
  MaximumNetDollarDeltaPerUnderlying: "1000",
  MaximumNetVegaPerVolatilityPoint: "100",
  Hedges: null,
  LiftedHalts: null,
  WorstStressLoss: "5",
  MaximumStressLoss: "1000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "100",
  LargestNearExpiryLoss: { UnderlyingSymbol: "BTC", ExpiryDate: "2026-12-04", Loss: "10" },
  NearExpiryLossToWarnAt: "1000",
} as unknown as DeskQuotingMessage;

const nothing: TakingOverReadings = {
  desk,
  requests: [],
  positions: [],
  results: null,
  hedgeResult: null,
  marks: null,
  calendar: null,
  news: null,
};
const read = (readings: Partial<TakingOverReadings>) => takingOverOf({ ...nothing, ...readings }, since, now);

const position = (optionId: string, expiryDate: string, lastTradedAt: number | null): DeskPosition => ({
  optionId,
  underlyingSymbol: "BTC",
  expiryDate,
  strike: 60_000,
  right: "Call",
  netQuantity: 2,
  averageOpenPrice: 1,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: lastTradedAt === null ? null : at(lastTradedAt),
});

const marked = (expiryDate: string, backAt: number): HeldDeskMarksMessage => ({
  UnderlyingSymbol: "BTC",
  ExpiryDate: expiryDate,
  AtTheMoneyShift: 1,
  SkewShift: 0,
  ChangedBy: "alice",
  BackToTheMarketAtUnixMilliseconds: backAt,
});

describe("what a trader taking over reads", () => {
  it("counts the requests settled, those traded, and says when more were settled than were read", () => {
    const settled = (outcome: SettledRequest["outcome"]) => ({ outcome }) as SettledRequest;

    expect(read({ requests: [settled("Traded"), settled("Expired"), settled("Traded")] })).toMatchObject({
      traded: 2,
      settled: 3,
      isTruncated: false,
    });
    expect(read({ requests: Array.from({ length: 500 }, () => settled("Expired")) }).isTruncated).toBe(true);
  });

  it("keeps the positions, hedges and halts of the period only, the latest trade first", () => {
    const hedge = (instant: number) => ({ ExecutedAtUnixMilliseconds: instant });
    const halt = (instant: number) => ({ LiftedAtUnixMilliseconds: instant });
    const reading = read({
      positions: [
        position("first", "2027-01-29", since),
        position("before", "2027-01-29", since - 1),
        position("last", "2027-01-29", now),
        position("never", "2027-01-29", null),
      ],
      desk: {
        ...desk,
        Hedges: [hedge(since - 1), hedge(since)],
        LiftedHalts: [halt(since - 1), halt(since)],
      } as unknown as DeskQuotingMessage,
    });

    expect(reading.positionsTraded.map(({ optionId }) => optionId)).toEqual(["last", "first"]);
    expect(reading.hedges).toEqual([hedge(since)]);
    expect(reading.liftedHalts).toEqual([halt(since)]);
    expect(reading.haltedSince).toBeNull();
    expect(read({}).hedges).toEqual([]);
    expect(read({ desk: { ...desk, IsHalted: true, HaltedAtUnixMilliseconds: since } }).haltedSince).toBe(since);
  });

  it("tells the result of the options and of the hedges apart, and what it does not know", () => {
    const measured = read({
      results: [{ underlyingSymbol: "BTC", result: 120, optionsMeasured: 2, optionsNotMeasured: 1 }],
      hedgeResult: { Result: "-20.5", UnderlyingsNotMeasured: [], Underlyings: [] },
    });

    expect(measured.options).toEqual({ amount: 120, optionsMeasured: 2, options: 3 });
    expect(measured.hedgeResult).toBe(-20.5);
    expect(read({})).toMatchObject({ options: null, hedgeResult: null });
    expect(
      read({ hedgeResult: { Result: null, UnderlyingsNotMeasured: ["BTC"], Underlyings: [] } }).hedgeResult,
    ).toBeNull();
  });

  it("puts the fullest limits first, five at most", () => {
    const limits = read({}).limits.map(({ label, underlyingSymbol }) => [label, underlyingSymbol]);

    expect(limits).toEqual([
      ["netVega", null],
      ["delta", "SOL"],
      ["delta", "ETH"],
      ["delta", "BTC"],
      ["nearExpiry", "BTC"],
    ]);
  });

  it("puts the marks that go back to the market first at the top, those with four hours or less named", () => {
    const soon = now + marksEndingSoonInMilliseconds;
    const { marks } = read({ marks: [marked("2027-01-29", soon + 1), marked("2027-03-26", soon)] });

    expect(marks?.map(({ ExpiryDate, isEndingSoon }) => [ExpiryDate, isEndingSoon])).toEqual([
      ["2027-03-26", true],
      ["2027-01-29", false],
    ]);
    expect(read({}).marks).toBeNull();
  });

  it("keeps the expiries of the next two days", () => {
    const expiries = read({
      positions: ["2026-12-04", "2026-12-05", "2026-12-06"].map((expiry) => position(expiry, expiry, null)),
    }).expiries;

    expect(expiries.map(({ expiryDate }) => expiryDate)).toEqual(["2026-12-04", "2026-12-05"]);
  });

  it("keeps the events of the next 24 hours and what the venues published in the period", () => {
    const event = (instant: number) => ({ kind: "Inflation" as const, scheduledAt: at(instant), source: "BLS" });
    const published = (instant: number) => ({
      venue: "Deribit",
      kind: "Maintenance" as const,
      title: "Upgrade",
      link: null,
      publishedAt: at(instant),
    });
    const reading = read({
      calendar: { events: [event(now - 1), event(now + 24 * hour), event(now + 24 * hour + 1)], unavailableKinds: [] },
      news: { announcements: [published(since - 1), published(since)], unavailableVenues: [] },
    });

    expect(reading.events).toEqual([event(now + 24 * hour)]);
    expect(reading.announcements).toEqual([published(since)]);
    expect(read({})).toMatchObject({ events: null, announcements: null });
  });
});
