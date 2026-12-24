import { GatewayRequestError, submitToGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type { DeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { hedgeDurationOf, participationRateOf } from "../quotes/hedgeOrderProgress";

export type HedgeSetting = { strategy: "Twap" | "Vwap" | "Pov"; participationRate: number };

export type HedgeComparisonRequest = {
  underlyingSymbol: string;
  side: "Buy" | "Sell";
  units: number;
  startsAt: string;
  endsAt: string;
  limitPrice: number | null;
  settings: HedgeSetting[];
};

export type ComparedHedge = HedgeSetting & {
  followsVolumeProfile: boolean;
  refusal: string | null;
  state: string | null;
  filled: number;
  averagePrice: number | null;
  slippageAgainstArrival: number | null;
  slippageAgainstTimeWeightedPrice: number | null;
  slippageAgainstVolumeWeightedPrice: number | null;
};

export type HedgeComparison = {
  underlyingSymbol: string;
  marketSamples: number;
  arrivalPrice: number | null;
  periodTimeWeightedPrice: number | null;
  periodVolumeWeightedPrice: number | null;
  periodTradedVolume: number;
  hedges: ComparedHedge[];
};

export type HedgeComparisonDraft = {
  underlyingSymbol: string;
  side: "Buy" | "Sell";
  units: string;
  startsAt: string;
  durationInMinutes: string;
  limitPrice: string;
  participations: readonly string[];
};

export type DraftProblem = "units" | "duration" | "start" | "notOver" | "limit" | "participation";

const minuteInMilliseconds = 60_000;
const hourInMilliseconds = 60 * minuteInMilliseconds;
const dayInMilliseconds = 24 * hourInMilliseconds;

export const hedgeComparisonsPath = "/api/backtests/hedge-comparisons";

const twoDigits = (part: number) => String(part).padStart(2, "0");

export function localInputOf(instant: number): string {
  const local = new Date(instant);
  const day = [local.getFullYear(), twoDigits(local.getMonth() + 1), twoDigits(local.getDate())].join("-");
  return `${day}T${twoDigits(local.getHours())}:${twoDigits(local.getMinutes())}`;
}

export function firstDraftOf(underlyingSymbol: string, now: number): HedgeComparisonDraft {
  const sameHourTheDayBefore = Math.floor((now - dayInMilliseconds) / hourInMilliseconds) * hourInMilliseconds;
  return {
    underlyingSymbol,
    side: "Buy",
    units: "10",
    startsAt: localInputOf(sameHourTheDayBefore),
    durationInMinutes: "60",
    limitPrice: "",
    participations: ["10", "20"],
  };
}

export function comparisonRequestOf(
  draft: HedgeComparisonDraft,
  language: DeskLanguage,
  now: number,
): HedgeComparisonRequest | DraftProblem {
  const units = amountToWire(draft.units, language);
  if (units === null) {
    return "units";
  }
  const minutes = hedgeDurationOf(draft.durationInMinutes);
  if (minutes === null) {
    return "duration";
  }
  const start = Date.parse(draft.startsAt);
  if (Number.isNaN(start)) {
    return "start";
  }
  const end = start + minutes * minuteInMilliseconds;
  if (end > now - minuteInMilliseconds) {
    return "notOver";
  }
  const limit = draft.limitPrice.trim() === "" ? null : amountToWire(draft.limitPrice, language);
  if (limit === null && draft.limitPrice.trim() !== "") {
    return "limit";
  }
  const shares = draft.participations
    .filter((typed) => typed.trim() !== "")
    .map((typed) => participationRateOf(typed, language));
  if (shares.includes(null)) {
    return "participation";
  }
  return {
    underlyingSymbol: draft.underlyingSymbol,
    side: draft.side,
    units: Number(units),
    startsAt: new Date(start).toISOString(),
    endsAt: new Date(end).toISOString(),
    limitPrice: limit === null ? null : Number(limit),
    settings: [
      { strategy: "Twap", participationRate: 0 },
      { strategy: "Vwap", participationRate: 0 },
      ...shares.map((share): HedgeSetting => ({ strategy: "Pov", participationRate: Number(share) })),
    ],
  };
}

export function compareHedges(request: HedgeComparisonRequest): Promise<HedgeComparison> {
  return submitToGateway<HedgeComparison>(hedgeComparisonsPath, request);
}

export function comparisonFailureOf(error: unknown): "historyUnavailable" | "refused" | "failed" {
  if (!(error instanceof GatewayRequestError)) {
    return "failed";
  }
  if (error.status === 503) {
    return "historyUnavailable";
  }
  return error.status === 400 ? "refused" : "failed";
}
