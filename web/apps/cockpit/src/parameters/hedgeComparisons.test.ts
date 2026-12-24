import { GatewayRequestError } from "@pricing/desk-kit/gateway/gatewayRequests";
import {
  comparisonFailureOf,
  comparisonRequestOf,
  firstDraftOf,
  type HedgeComparisonDraft,
  localInputOf,
} from "./hedgeComparisons";

const now = Date.UTC(2026, 11, 24, 12, 34);
const draft: HedgeComparisonDraft = {
  ...firstDraftOf("BTC", now),
  startsAt: localInputOf(Date.UTC(2026, 11, 23, 9)),
};
const requestOf = (changed: Partial<HedgeComparisonDraft>) => comparisonRequestOf({ ...draft, ...changed }, "en", now);

describe("the hedges to compare", () => {
  it("starts from an hour of the day before", () => {
    const first = firstDraftOf("ETH", now);
    expect(Date.parse(first.startsAt)).toBe(Date.UTC(2026, 11, 23, 12));
    expect(first).toMatchObject({ underlyingSymbol: "ETH", side: "Buy", durationInMinutes: "60", limitPrice: "" });
  });

  it("writes a date as its field reads it, in local time", () => {
    expect(localInputOf(new Date(2026, 0, 2, 3, 4).getTime())).toBe("2026-01-02T03:04");
  });

  it("asks for TWAP, VWAP and each share of the volume typed", () => {
    expect(requestOf({ units: "1,234.5", limitPrice: "90,000", participations: ["12.5", " "] })).toEqual({
      underlyingSymbol: "BTC",
      side: "Buy",
      units: 1234.5,
      startsAt: "2026-12-23T09:00:00.000Z",
      endsAt: "2026-12-23T10:00:00.000Z",
      limitPrice: 90000,
      settings: [
        { strategy: "Twap", participationRate: 0 },
        { strategy: "Vwap", participationRate: 0 },
        { strategy: "Pov", participationRate: 0.125 },
      ],
    });
    expect(requestOf({})).toMatchObject({ limitPrice: null, settings: { length: 4 } });
  });

  it.each([
    ["units", { units: "0" }],
    ["duration", { durationInMinutes: "1441" }],
    ["start", { startsAt: "" }],
    ["limit", { limitPrice: "abc" }],
    ["participation", { participations: ["10", "51"] }],
  ] as const)("names the %s that cannot be read", (problem, changed) => {
    expect(requestOf(changed)).toBe(problem);
  });

  it("waits for the period to be over since a minute", () => {
    const startsAt = localInputOf(now - 11 * 60_000);
    expect(requestOf({ startsAt, durationInMinutes: "10" })).toMatchObject({ units: 10 });
    expect(requestOf({ startsAt, durationInMinutes: "11" })).toBe("notOver");
  });

  it("tells a silent history from a refusal and from any other failure", () => {
    const answered = (status: number) => comparisonFailureOf(new GatewayRequestError(status, "/api/backtests"));
    expect([503, 400, 500].map(answered)).toEqual(["historyUnavailable", "refused", "failed"]);
    expect(comparisonFailureOf(new TypeError("network"))).toBe("failed");
  });
});
