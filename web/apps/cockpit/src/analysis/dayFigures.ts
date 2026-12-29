import type {
  DeskLiftedHaltMessage,
  DeskQuotingMessage,
  HedgeResultMessage,
  ValueAtRiskMessage,
} from "@pricing/desk-kit/wire/deskWire.generated";
import type { DeskPosition } from "../positions/positionMarks";
import { totalFeesOf } from "../quotes/executionFees";
import { type LimitUsage, limitUsagesOf } from "../quotes/limitUsage";
import type { ClientProfitLine } from "./clientProfits";
import { type DeskResult, deskResultOf, type UnderlyingResult } from "./deskResult";
import { mostRequestsAnalysed, type SettledRequest } from "./settledRequests";

export type DayReadings = {
  requests: readonly SettledRequest[];
  profits: readonly ClientProfitLine[];
  positions: readonly DeskPosition[];
  results: readonly UnderlyingResult[] | null;
  desk: DeskQuotingMessage;
  valueAtRisk: ValueAtRiskMessage | null;
  hedgeResult: HedgeResultMessage | null;
};

export type DayFigures = {
  settled: number;
  traded: number;
  rejected: number;
  hitRatio: number | null;
  isTruncated: boolean;
  trades: number;
  measuredTrades: number;
  margin: number | null;
  marketMove: number | null;
  realized: number;
  result: DeskResult | null;
  hedgeResult: number | null;
  resultWithHedges: number | null;
  hedges: number;
  hedgeFees: number;
  limits: LimitUsage[];
  limitsClose: number;
  valueAtRisk: number | null;
  haltedSince: number | null;
  liftedHalts: DeskLiftedHaltMessage[];
};

export const hedgesKeptByTheDesk = 50;

export function startOfTheDay(now: number): number {
  const midnight = new Date(now);
  midnight.setHours(0, 0, 0, 0);
  return midnight.getTime();
}

export function reportFileNameOf(drawnUpAt: number): string {
  const day = new Date(drawnUpAt);
  const twoDigits = (value: number) => String(value).padStart(2, "0");
  return `desk-report-${day.getFullYear()}-${twoDigits(day.getMonth() + 1)}-${twoDigits(day.getDate())}.csv`;
}

function sumOf<Line>(lines: readonly Line[], amountOf: (line: Line) => number): number {
  return lines.reduce((total, line) => total + amountOf(line), 0);
}

function resultWithHedgesOf(options: DeskResult | null, hedges: number | null): number | null {
  const optionsAmount = options?.amount ?? null;
  return optionsAmount === null || hedges === null ? null : optionsAmount + hedges;
}

export function dayFiguresOf(readings: DayReadings, dayStart: number): DayFigures {
  const { requests, profits, positions, results, desk, valueAtRisk } = readings;
  const result = results && deskResultOf(results);
  const hedgeResult = readings.hedgeResult?.Result ? Number(readings.hedgeResult.Result) : null;
  const countOf = (outcome: SettledRequest["outcome"]) =>
    requests.filter((request) => request.outcome === outcome).length;
  const traded = countOf("Traded");
  const measuredTrades = sumOf(profits, (line) => line.measuredTrades);
  const hedges = (desk.Hedges ?? []).filter((hedge) => hedge.ExecutedAtUnixMilliseconds >= dayStart);
  const limits = limitUsagesOf(desk);
  return {
    settled: requests.length,
    traded,
    rejected: countOf("Rejected"),
    hitRatio: requests.length === 0 ? null : traded / requests.length,
    isTruncated: requests.length >= mostRequestsAnalysed,
    trades: sumOf(profits, (line) => line.trades),
    measuredTrades,
    margin: measuredTrades === 0 ? null : sumOf(profits, (line) => line.marginAtTrade),
    marketMove: measuredTrades === 0 ? null : sumOf(profits, (line) => line.marketMove),
    realized: sumOf(positions, (position) => position.realizedProfitAndLoss),
    result,
    hedgeResult,
    resultWithHedges: resultWithHedgesOf(result, hedgeResult),
    hedges: hedges.length,
    hedgeFees: totalFeesOf(hedges),
    limits,
    limitsClose: limits.filter((limit) => limit.level !== "comfortable").length,
    valueAtRisk: valueAtRisk?.Losses?.At99Percent ?? null,
    haltedSince: desk.IsHalted ? desk.HaltedAtUnixMilliseconds : null,
    liftedHalts: (desk.LiftedHalts ?? []).filter((halt) => halt.LiftedAtUnixMilliseconds >= dayStart),
  };
}

export type ReportLine = { label: string; value: string };

export type ReportSection = { title: string; lines: ReportLine[] };

const quoted = (text: string) => `"${text.replaceAll('"', '""')}"`;

export function reportCsvOf(sections: readonly ReportSection[]): string {
  return sections
    .flatMap((section) => section.lines.map((line) => [section.title, line.label, line.value].map(quoted).join(";")))
    .join("\r\n");
}
