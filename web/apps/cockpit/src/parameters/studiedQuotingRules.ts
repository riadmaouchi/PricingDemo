import { GatewayRequestError, readFromGateway, submitToGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type { AutoPricingRulesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import {
  type ComparedQuotingRule,
  type ComparedQuotingRules,
  halfSpreadWithoutARuleInTicks,
  settingsUnderSpreadChanges,
} from "./quotingRulesComparisons";

export type StudiedDay = {
  day: string;
  recordedRequests: number;
  withoutATrade: number;
  withoutAMarket: number;
  partsTooBusyToReplay: number;
  isUnanswered: boolean;
  settings: ComparedQuotingRules[];
};

export type QuotingRulesStudy = {
  id: string;
  underlyingSymbol: string;
  askedAt: string;
  firstDay: string;
  lastDay: string;
  isFinished: boolean;
  days: StudiedDay[];
  settings: { rules: ComparedQuotingRule[]; total: ComparedQuotingRules }[];
};

export type QuotingRulesStudyRequest = {
  underlyingSymbol: string;
  firstDay: string;
  lastDay: string;
  clientTiers: Record<string, string>;
  settings: { rules: ComparedQuotingRule[] }[];
};

export type QuotingRulesStudyDraft = {
  underlyingSymbol: string;
  firstDay: string;
  lastDay: string;
  spreadChanges: readonly string[];
};

export type StudyProblem = "days" | "notOver" | "spreadChange";
export type StudyFailure = "unfinished" | "unavailable" | "failed";

export const quotingRulesStudiesPath = "/api/backtests/quoting-rules-studies";
export const quotingRulesStudiesQueryKey = ["quoting-rules-studies"] as const;
const studyRefreshInMilliseconds = 5_000;

const dayInMilliseconds = 86_400_000;
const longestStudyInDays = 14;
const daysOfTheFirstDraft = 5;

const dayOf = (instant: number) => new Date(instant).toISOString().slice(0, 10);

export function firstStudyDraftOf(underlyingSymbol: string, now: number): QuotingRulesStudyDraft {
  return {
    underlyingSymbol,
    firstDay: dayOf(now - daysOfTheFirstDraft * dayInMilliseconds),
    lastDay: dayOf(now - dayInMilliseconds),
    spreadChanges: ["1", "2", "3"],
  };
}

export function studiedDaysOf({ firstDay, lastDay }: Pick<QuotingRulesStudy, "firstDay" | "lastDay">): number {
  return (Date.parse(lastDay) - Date.parse(firstDay)) / dayInMilliseconds + 1;
}

export function quotingRulesStudyOf(
  draft: QuotingRulesStudyDraft,
  desk: AutoPricingRulesMessage,
  now: number,
): QuotingRulesStudyRequest | StudyProblem {
  const days = studiedDaysOf(draft);
  if (!(days >= 1 && days <= longestStudyInDays)) {
    return "days";
  }
  if (draft.lastDay >= dayOf(now)) {
    return "notOver";
  }
  const asked = settingsUnderSpreadChanges(draft.underlyingSymbol, desk.Rules, draft.spreadChanges);
  if (asked === null) {
    return "spreadChange";
  }
  return {
    underlyingSymbol: draft.underlyingSymbol,
    firstDay: draft.firstDay,
    lastDay: draft.lastDay,
    clientTiers: Object.fromEntries(desk.ClientTiers.map((line) => [line.ClientId, line.Tier])),
    settings: asked.settings,
  };
}

export function studyRefreshOf(studies: readonly Pick<QuotingRulesStudy, "isFinished">[] | undefined): number | false {
  return studies?.[0]?.isFinished === false ? studyRefreshInMilliseconds : false;
}

export function spreadChangeOf(rules: readonly ComparedQuotingRule[]): number {
  const ofEveryRequest = rules.at(-1);
  return ofEveryRequest === undefined ? 0 : ofEveryRequest.halfSpreadInTicks - halfSpreadWithoutARuleInTicks;
}

export function studyFailureOf(error: unknown): StudyFailure {
  const status = error instanceof GatewayRequestError ? error.status : null;
  if (status === 409) {
    return "unfinished";
  }
  return status === 503 ? "unavailable" : "failed";
}

export const latestStudies = () => readFromGateway<QuotingRulesStudy[]>(quotingRulesStudiesPath);

export const studyQuotingRules = (request: QuotingRulesStudyRequest) =>
  submitToGateway<QuotingRulesStudy>(quotingRulesStudiesPath, request);
