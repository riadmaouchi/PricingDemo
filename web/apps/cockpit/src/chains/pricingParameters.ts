import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import { type GatewayRequestError, readFromGateway, replaceOnGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";

export type PricingInputs = Wire.PricingInputsMessage;

export type UnderlyingPricingParameters = {
  underlyingSymbol: string;
  volatility: number;
  riskFreeRate: number;
  dividendYield: number;
  version: number;
  updatedAt: string;
  forcesVolatility: boolean;
  forcesCarry: boolean;
  origin: "Trader" | "Calibration";
  changedBy: string;
  expiryHolds?: ExpiryPricingHold[] | null;
};

export type ExpiryPricingHold = {
  expiryDate: string;
  volatility: number | null;
  riskFreeRate: number | null;
  dividendYield: number | null;
};

export type ExpiryHoldChange = Omit<ExpiryPricingHold, "expiryDate"> & {
  expectedVersion: number;
  reason: string | null;
};

export type PricingParametersRevision = {
  version: number;
  volatility: number;
  riskFreeRate: number;
  dividendYield: number;
  forcesVolatility: boolean;
  forcesCarry: boolean;
  origin: "Trader" | "Calibration";
  changedBy: string;
  changedAt: string;
  reason?: string | null;
};

export type PricingParametersDraft = {
  volatilityPercent: string;
  riskFreeRatePercent: string;
  dividendYieldPercent: string;
  forcesVolatility: boolean;
  forcesCarry: boolean;
  reason: string;
};

export type PricingParametersChange = {
  volatility: number;
  riskFreeRate: number;
  dividendYield: number;
  expectedVersion: number;
  forcesVolatility: boolean;
  forcesCarry: boolean;
  reason: string | null;
};

export const parametersRefusals = ["ReasonRequired", "ChangeTooLarge", "ReasonTooLong"] as const;

export type ParametersRefusal = (typeof parametersRefusals)[number];

export function parametersRefusalOf(refusal: string | null): ParametersRefusal | null {
  return (parametersRefusals as readonly (string | null)[]).includes(refusal) ? (refusal as ParametersRefusal) : null;
}

export function parametersFailureOf(error: GatewayRequestError) {
  const refusal = parametersRefusalOf(error.refusal);
  if (refusal) {
    return `parameters.refusals.${refusal}` as const;
  }
  if (error.status === 409) {
    return "parameters.conflict";
  }
  return error.status === 403 ? "parameters.forbidden" : "parameters.failed";
}

export type DraftProblem = "volatility" | "riskFreeRate" | "dividendYield";

const pricingInputsRefreshInMilliseconds = 2_000;
const shownRevisions = 10;
const percentDigits = 4;

const parametersPath = (underlyingSymbol: string) =>
  `/api/pricing-parameters/underlying-pricing-parameters/${encodeURIComponent(underlyingSymbol)}`;

export const pricingParametersQueryKey = (underlyingSymbol: string) =>
  ["pricing-parameters", underlyingSymbol] as const;

export const pricingInputsQueryKey = (underlyingSymbol: string, expiryDate: string) =>
  ["pricing-inputs", underlyingSymbol, expiryDate] as const;

export const pricingParametersRevisionsQueryKey = (underlyingSymbol: string, version: number | undefined) =>
  [...pricingParametersQueryKey(underlyingSymbol), "revisions", version] as const;

export async function describePricingInputs(
  underlyingSymbol: string,
  expiryDate: string,
): Promise<PricingInputs | null> {
  return invokeOnOptionChainHub(
    await optionChainConnection.connected(),
    "DescribePricingInputs",
    underlyingSymbol,
    expiryDate,
  );
}

export function usePricingInputs(underlyingSymbol: string, expiryDate: string, readInputs = describePricingInputs) {
  return useQuery({
    queryKey: pricingInputsQueryKey(underlyingSymbol, expiryDate),
    queryFn: () => readInputs(underlyingSymbol, expiryDate),
    refetchInterval: pricingInputsRefreshInMilliseconds,
  });
}

export function usePricingParameters(underlyingSymbol: string) {
  return useQuery({
    queryKey: pricingParametersQueryKey(underlyingSymbol),
    queryFn: () => readFromGateway<UnderlyingPricingParameters>(parametersPath(underlyingSymbol)),
  });
}

export function usePricingParametersRevisions(underlyingSymbol: string, version: number | undefined) {
  return useQuery({
    queryKey: pricingParametersRevisionsQueryKey(underlyingSymbol, version),
    queryFn: () =>
      readFromGateway<PricingParametersRevision[]>(
        `${parametersPath(underlyingSymbol)}/revisions?count=${shownRevisions}`,
      ),
    enabled: version !== undefined,
  });
}

export function changePricingParameters(underlyingSymbol: string, change: PricingParametersChange): Promise<void> {
  return replaceOnGateway(parametersPath(underlyingSymbol), change);
}

export function holdExpiryParameters(
  underlyingSymbol: string,
  expiryDate: string,
  change: ExpiryHoldChange,
): Promise<void> {
  return replaceOnGateway(`${parametersPath(underlyingSymbol)}/expiries/${expiryDate}`, change);
}

function percentText(fraction: number): string {
  return String(Number((fraction * 100).toFixed(percentDigits)));
}

export function draftOf(parameters: UnderlyingPricingParameters): PricingParametersDraft {
  return {
    volatilityPercent: percentText(parameters.volatility),
    riskFreeRatePercent: percentText(parameters.riskFreeRate),
    dividendYieldPercent: percentText(parameters.dividendYield),
    forcesVolatility: parameters.forcesVolatility,
    forcesCarry: parameters.forcesCarry,
    reason: "",
  };
}

const decimalPercent = /^-?\d+(\.\d+)?$/;

function fractionOf(percent: string): number | null {
  const normalized = percent.trim().replace(",", ".");
  return decimalPercent.test(normalized) ? Number(normalized) / 100 : null;
}

const draftFields: readonly [DraftProblem, keyof PricingParametersDraft, (fraction: number) => boolean][] = [
  ["volatility", "volatilityPercent", (fraction) => fraction > 0 && fraction <= 5],
  ["riskFreeRate", "riskFreeRatePercent", (fraction) => fraction >= -0.1 && fraction <= 1],
  ["dividendYield", "dividendYieldPercent", (fraction) => fraction >= -0.1 && fraction <= 1],
];

export function changeOf(
  draft: PricingParametersDraft,
  expectedVersion: number,
): { change: PricingParametersChange; problems: [] } | { change: null; problems: DraftProblem[] } {
  const fractions = draftFields.map(([, field]) => fractionOf(String(draft[field])));
  const problems = draftFields
    .filter(([, , isInRange], index) => {
      const fraction = fractions[index] ?? null;
      return fraction === null || !isInRange(fraction);
    })
    .map(([problem]) => problem);
  if (problems.length > 0) {
    return { change: null, problems };
  }
  const [volatility, riskFreeRate, dividendYield] = fractions as number[];
  return {
    change: {
      volatility: volatility as number,
      riskFreeRate: riskFreeRate as number,
      dividendYield: dividendYield as number,
      expectedVersion,
      forcesVolatility: draft.forcesVolatility,
      forcesCarry: draft.forcesCarry,
      reason: draft.reason.trim() === "" ? null : draft.reason.trim(),
    },
    problems: [],
  };
}

const knownSources = ["Smile", "PutCallParity", "Futures", "Parameters", "ForcedByTheDesk"] as const;

export type InputSource = (typeof knownSources)[number];

export function inputSourceOf(source: string): InputSource {
  return knownSources.find((known) => known === source) ?? "Parameters";
}

export type DeskVolatilityMarks = Wire.DeskVolatilityMarksMessage;

export type DeskMarksDraft = { atTheMoneyShift: string; skewShift: string; reason: string };

export const deskMarksRejections = ["ReasonRequired", "ChangeTooLarge", "ReasonTooLong", "OutOfRange"] as const;

export type DeskMarksRejection = (typeof deskMarksRejections)[number];

export function deskMarksRejectionOf(rejection: string | null): DeskMarksRejection | null {
  return (deskMarksRejections as readonly (string | null)[]).includes(rejection)
    ? (rejection as DeskMarksRejection)
    : null;
}

export type DeskMarksProblem = "atTheMoneyShift" | "skewShift";

export const maximumAtTheMoneyShift = 30;
export const maximumSkewShift = 20;

export const deskMarksQueryKey = (underlyingSymbol: string, expiryDate: string) =>
  ["desk-volatility-marks", underlyingSymbol, expiryDate] as const;

export async function describeDeskMarks(underlyingSymbol: string, expiryDate: string): Promise<DeskVolatilityMarks> {
  return invokeOnOptionChainHub(
    await optionChainConnection.connected(),
    "DescribeDeskVolatilityMarks",
    underlyingSymbol,
    expiryDate,
  );
}

export async function changeDeskMarks(
  underlyingSymbol: string,
  expiryDate: string,
  atTheMoneyShift: number,
  skewShift: number,
  expectedVersion: number,
  reason: string | null,
): Promise<Wire.DeskVolatilityMarksChangeMessage> {
  return invokeOnOptionChainHub(
    await optionChainConnection.connected(),
    "ChangeDeskVolatilityMarks",
    underlyingSymbol,
    expiryDate,
    atTheMoneyShift,
    skewShift,
    expectedVersion,
    reason,
  );
}

export function useDeskMarks(
  underlyingSymbol: string,
  expiryDate: string,
  enabled: boolean,
  readMarks = describeDeskMarks,
) {
  return useQuery({
    queryKey: deskMarksQueryKey(underlyingSymbol, expiryDate),
    queryFn: () => readMarks(underlyingSymbol, expiryDate),
    enabled,
  });
}

export function deskMarksDraftOf(marks: DeskVolatilityMarks): DeskMarksDraft {
  return { atTheMoneyShift: String(marks.AtTheMoneyShift), skewShift: String(marks.SkewShift), reason: "" };
}

function pointsOf(text: string): number | null {
  const normalized = text.trim().replace(",", ".");
  return decimalPercent.test(normalized) ? Number(normalized) : null;
}

export function deskMarksChangeOf(
  draft: DeskMarksDraft,
):
  | { atTheMoneyShift: number; skewShift: number; reason: string | null; problems: [] }
  | { problems: DeskMarksProblem[] } {
  const atTheMoneyShift = pointsOf(draft.atTheMoneyShift);
  const skewShift = pointsOf(draft.skewShift);
  const problems: DeskMarksProblem[] = [];
  if (atTheMoneyShift === null || Math.abs(atTheMoneyShift) > maximumAtTheMoneyShift) {
    problems.push("atTheMoneyShift");
  }
  if (skewShift === null || Math.abs(skewShift) > maximumSkewShift) {
    problems.push("skewShift");
  }
  return problems.length > 0
    ? { problems }
    : {
        atTheMoneyShift: atTheMoneyShift as number,
        skewShift: skewShift as number,
        reason: draft.reason.trim() === "" ? null : draft.reason.trim(),
        problems: [],
      };
}
