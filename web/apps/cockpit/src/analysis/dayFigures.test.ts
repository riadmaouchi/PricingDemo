import type {
  DeskHedgeMessage,
  DeskQuotingMessage,
  ValueAtRiskMessage,
} from "@pricing/desk-kit/wire/deskWire.generated";
import { describe, expect, it } from "vitest";
import type { DeskPosition } from "../positions/positionMarks";
import type { ClientProfitLine } from "./clientProfits";
import { type DayReadings, dayFiguresOf, reportCsvOf, reportFileNameOf, startOfTheDay } from "./dayFigures";
import type { SettledRequest } from "./settledRequests";

const dayStart = 1_000;

const hedgeAt = (ExecutedAtUnixMilliseconds: number, Fees: string) =>
  ({ ExecutedAtUnixMilliseconds, Fees }) as DeskHedgeMessage;

const requestWith = (outcome: SettledRequest["outcome"]) => ({ outcome }) as SettledRequest;

const profitOf = (measuredTrades: number): ClientProfitLine => ({
  clientId: "ada",
  trades: 3,
  measuredTrades,
  marginAtTrade: 100,
  marketMove: -30,
  tradedDollarDelta: 0,
});

const desk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "4500000", VegaPerVolatilityPoint: "0" }],
  NetVegaPerVolatilityPoint: "1000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "150000",
  AbsenceHaltAtUnixMilliseconds: null,
  LiftedHalts: [],
  LimitRaises: [],
  Hedges: [hedgeAt(999, "50"), hedgeAt(1_000, "7"), hedgeAt(1_500, "5")],
  WorstStressLoss: "2000000",
  MaximumStressLoss: "1000000",
  LargestExpiryVega: { UnderlyingSymbol: "ETH", ExpiryDate: "2027-01-29", VegaPerVolatilityPoint: "15000" },
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  AwaitedHedges: null,
  PresentTraders: null,
  SignsAs: null,
};

const readings = (overrides: Partial<DayReadings> = {}): DayReadings => ({
  requests: [requestWith("Traded"), requestWith("Traded"), requestWith("Rejected"), requestWith("Expired")],
  profits: [profitOf(2), profitOf(1)],
  positions: [{ realizedProfitAndLoss: 40 }, { realizedProfitAndLoss: -15 }] as DeskPosition[],
  results: [{ underlyingSymbol: "BTC", result: 75, optionsMeasured: 2, optionsNotMeasured: 1 }],
  desk,
  valueAtRisk: { Losses: { At99Percent: 1_234 } } as ValueAtRiskMessage,
  hedgeResult: { Result: "-30.5", UnderlyingsNotMeasured: [], Underlyings: [] },
  ...overrides,
});

describe("figures of the day", () => {
  it("adds up the requests, the result, the hedges of the day and the risk", () => {
    expect(dayFiguresOf(readings(), dayStart)).toMatchObject({
      settled: 4,
      traded: 2,
      rejected: 1,
      hitRatio: 0.5,
      isTruncated: false,
      trades: 6,
      measuredTrades: 3,
      margin: 200,
      marketMove: -60,
      realized: 25,
      result: { amount: 75, optionsMeasured: 2, options: 3 },
      hedgeResult: -30.5,
      resultWithHedges: 44.5,
      hedges: 2,
      hedgeFees: 12,
      limitsClose: 2,
      valueAtRisk: 1_234,
      haltedSince: null,
      liftedHalts: [],
    });
  });

  it("leaves unknown what nothing measured rather than calling it zero", () => {
    const quiet = dayFiguresOf(
      readings({
        requests: [],
        profits: [profitOf(0)],
        results: null,
        valueAtRisk: null,
        desk: { ...desk, Hedges: null },
      }),
      dayStart,
    );

    expect(quiet).toMatchObject({
      hitRatio: null,
      margin: null,
      marketMove: null,
      result: null,
      valueAtRisk: null,
      hedges: 0,
      hedgeFees: 0,
    });
    expect(
      dayFiguresOf(readings({ valueAtRisk: { Losses: null } as ValueAtRiskMessage }), dayStart).valueAtRisk,
    ).toBeNull();
  });

  it("gives no result of the desk while its options or its hedges are not measured", () => {
    const resultsOf = (overrides: Parameters<typeof readings>[0]) => {
      const { hedgeResult, resultWithHedges } = dayFiguresOf(readings(overrides), dayStart);
      return { hedgeResult, resultWithHedges };
    };
    const notMeasured = { Result: null, UnderlyingsNotMeasured: ["ETH"], Underlyings: [] };

    expect(resultsOf({ hedgeResult: null })).toEqual({ hedgeResult: null, resultWithHedges: null });
    expect(resultsOf({ hedgeResult: notMeasured })).toEqual({ hedgeResult: null, resultWithHedges: null });
    expect(resultsOf({ results: null })).toEqual({ hedgeResult: -30.5, resultWithHedges: null });
    expect(resultsOf({ hedgeResult: { Result: "0", UnderlyingsNotMeasured: [], Underlyings: [] } })).toEqual({
      hedgeResult: 0,
      resultWithHedges: 75,
    });
  });

  it("tells since when the desk is halted and when the requests were cut", () => {
    const figures = dayFiguresOf(
      readings({
        desk: { ...desk, IsHalted: true, HaltedAtUnixMilliseconds: 900 },
        requests: Array.from({ length: 500 }, () => requestWith("Expired")),
      }),
      dayStart,
    );

    expect(figures.haltedSince).toBe(900);
    expect(figures.isTruncated).toBe(true);
  });

  it("lists the halts lifted today, even those started the day before", () => {
    const haltLiftedAt = (liftedAt: number) => ({
      HaltedAtUnixMilliseconds: dayStart - 5_000,
      HaltedBy: "ada",
      Reason: "venue outage",
      LiftedAtUnixMilliseconds: liftedAt,
      LiftedBy: "grace",
    });
    const today = haltLiftedAt(dayStart);
    const lifted = (halts: DeskQuotingMessage["LiftedHalts"]) =>
      dayFiguresOf(readings({ desk: { ...desk, LiftedHalts: halts } }), dayStart).liftedHalts;

    expect(lifted([today, haltLiftedAt(dayStart - 1)])).toEqual([today]);
    expect(lifted(null)).toEqual([]);
  });

  it("starts the day at midnight for the trader", () => {
    const start = new Date(startOfTheDay(new Date(2026, 11, 28, 17, 45, 12, 8).getTime()));

    expect(start).toEqual(new Date(2026, 11, 28));
  });

  it("names the file after the day of the trader, just after midnight as just before", () => {
    expect(reportFileNameOf(new Date(2027, 0, 5, 0, 1).getTime())).toBe("desk-report-2027-01-05.csv");
    expect(reportFileNameOf(new Date(2027, 0, 5, 23, 59).getTime())).toBe("desk-report-2027-01-05.csv");
  });

  it("writes one quoted line per figure", () => {
    expect(
      reportCsvOf([
        { title: "Risk", lines: [{ label: 'the "delta"', value: "1;2" }] },
        { title: "Hedges", lines: [{ label: "fees", value: "3" }] },
      ]),
    ).toBe('"Risk";"the ""delta""";"1;2"\r\n"Hedges";"fees";"3"');
  });
});
