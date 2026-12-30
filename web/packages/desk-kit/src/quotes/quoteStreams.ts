import type { DeskLanguage } from "../i18n/deskLanguage";
import { addQuoteMessages } from "../i18n/quoteMessages";
import type { Refined } from "../wire/deskWire";
import type * as Wire from "../wire/deskWire.generated";
import type { ListedStrike, StrategyKind, StrategyLegRequest } from "./strategies";

addQuoteMessages();

type QuoteStreamStatus = "Streaming" | "Pulled" | "Accepted" | "Cancelled" | "Expired" | "Rejected";

type QuoteDecisionKind =
  | "Requested"
  | "AutomaticPricingAdjusted"
  | "PricedManually"
  | "Pulled"
  | "Resumed"
  | "Rejected"
  | "HitRefused"
  | "Traded"
  | "Cancelled"
  | "Expired"
  | "Restored"
  | "VolatilityShifted"
  | "TakenOn"
  | "HandedOver"
  | "Released";

export type QuoteDecisionMessage = Refined<Wire.QuoteDecisionMessage, { Kind: QuoteDecisionKind }>;

export type ClientSide = "Buy" | "Sell";

type StrategyLegMessage = Refined<Wire.StrategyLegMessage, { Right: "Call" | "Put"; Direction: ClientSide }>;

export type QuoteStreamMessage = Refined<
  Wire.QuoteStreamMessage,
  {
    Right: "Call" | "Put";
    Status: QuoteStreamStatus;
    Mode: "Automatic" | "Manual";
    TradeSide: ClientSide | null;
    Decisions: QuoteDecisionMessage[];
    Legs: StrategyLegMessage[];
  }
>;

export const volatilityStep = 0.5;
export const volatilityTenth = 0.1;
export const maximumVolatilityShift = 20;

export function volatilityShiftOf(stream: QuoteStreamMessage): number {
  return stream.DeskPricing?.VolatilityShift ?? 0;
}

export function shiftedVolatility(currentShift: number, change: number, step = volatilityStep): number {
  const shifted = Number((Math.round((currentShift + change) / step) * step).toFixed(1));
  return Math.max(-maximumVolatilityShift, Math.min(maximumVolatilityShift, shifted));
}

export type PricedLeg = {
  optionId: string;
  label: string;
  theoreticalValue: number;
  modelVolatility: number;
  forward: number;
  volatilitySource: string;
  carrySource: string;
  parametersVersion: number;
  screenBid: number | null;
  screenAsk: number | null;
};

export function pricedLegsOf(stream: QuoteStreamMessage): PricedLeg[] {
  return (stream.DeskPricing?.PricedWith ?? []).map((leg) => {
    const described = stream.Legs.find((candidate) => candidate.OptionId === leg.OptionId);
    const strike = described?.Strike ?? stream.Strike;
    const right = described?.Right ?? stream.Right;
    return {
      optionId: leg.OptionId,
      label: `${strike} ${right === "Call" ? "C" : "P"}`,
      theoreticalValue: leg.TheoreticalValue,
      modelVolatility: leg.ModelVolatility,
      forward: leg.Forward,
      volatilitySource: leg.VolatilitySource,
      carrySource: leg.CarrySource,
      parametersVersion: leg.ParametersVersion,
      screenBid: leg.ScreenBid ? amountOf(leg.ScreenBid) : null,
      screenAsk: leg.ScreenAsk ? amountOf(leg.ScreenAsk) : null,
    };
  });
}

export function tradeAgainstScreenMidOf(stream: QuoteStreamMessage): number | null {
  if (!stream.TradePrice || !stream.ScreenMidAtTrade) {
    return null;
  }
  const difference = amountOf(stream.TradePrice) - amountOf(stream.ScreenMidAtTrade);
  return Number.isFinite(difference) ? difference : null;
}

export function isStrategy(stream: QuoteStreamMessage): boolean {
  return stream.Legs.length > 1;
}

export type QuoteAcceptanceMessage = Wire.QuoteAcceptanceMessage;

export type QuotedOptionRequest = {
  optionId: string;
  underlyingSymbol: string;
  expiryDate: string;
  strike: number;
  right: "Call" | "Put";
  chainStrikes?: ListedStrike[];
  side?: ClientSide;
  closes?: { side: "Buy" | "Sell"; contracts: number };
  rolls?: { side: "Buy" | "Sell"; contracts: number };
  asked?: { side: "Buy" | "Sell" | null; contracts: number };
  strategy?: { kind: StrategyKind; legs: StrategyLegRequest[] };
};

const maximumSkewInTicks = 50;

export const maximumRejectionReasonLength = 200;

export const passReasonCodes = ["sizeTooLarge", "marketTooFast", "noAppetite"] as const;

export type PassReasonCode = (typeof passReasonCodes)[number];

const passReasonPrefix = "reason:";

export function passReasonOf(code: PassReasonCode): string {
  return `${passReasonPrefix}${code}`;
}

export function rejectionReasonShown(reason: string | null, translate: (key: string) => string): string {
  if (reason === null) {
    return "";
  }
  const code = reason.startsWith(passReasonPrefix) ? reason.slice(passReasonPrefix.length) : null;
  return code !== null && (passReasonCodes as readonly string[]).includes(code)
    ? translate(`quotes.passReasons.${code}`)
    : reason;
}

const haltReasonCodes = ["noTraderPresent"] as const;

export function haltReasonShown(reason: string | null, translate: (key: string) => string): string {
  if (reason === null) {
    return "";
  }
  const code = reason.startsWith(passReasonPrefix) ? reason.slice(passReasonPrefix.length) : null;
  return code !== null && (haltReasonCodes as readonly string[]).includes(code)
    ? translate(`blotter.haltReasons.${code}`)
    : reason;
}

export function rejectionReasonOf(typed: string): string | null {
  const reason = typed.trim();
  return reason.length > 0 && reason.length <= maximumRejectionReasonLength ? reason : null;
}

export function latestDecisionsFirst(stream: QuoteStreamMessage): QuoteDecisionMessage[] {
  return [...stream.Decisions].reverse();
}

export const quantityPresets = ["1", "5", "10", "25"] as const;

export function isSizeAdjusted(stream: QuoteStreamMessage): boolean {
  return stream.SizeTicksOnBid > 0 || stream.SizeTicksOnAsk > 0;
}

export function isMadeAgainstAScreen(stream: QuoteStreamMessage): boolean {
  return stream.ScreenBid !== null || stream.ScreenAsk !== null;
}

export type RequestActionName =
  | "Hit"
  | "Cancel"
  | "AskAgain"
  | "AdjustAutomaticPricing"
  | "PriceManually"
  | "PriceByLeg"
  | "ShiftVolatility"
  | "Pull"
  | "Resume"
  | "Reject"
  | "Assign";

export function allows(stream: QuoteStreamMessage, action: RequestActionName): boolean {
  return stream.Actions?.includes(action) ?? false;
}

export function isOpen(stream: QuoteStreamMessage): boolean {
  return stream.Status === "Streaming" || stream.Status === "Pulled";
}

export function clientPriceOf(stream: QuoteStreamMessage, side: ClientSide): string | null {
  return side === "Buy" ? stream.Ask : stream.Bid;
}

export function millisecondsLeftToHit(stream: QuoteStreamMessage, nowUnixMilliseconds: number): number {
  if (stream.Status !== "Streaming" || stream.ValidUntilUnixMilliseconds === null) {
    return 0;
  }
  return Math.max(0, stream.ValidUntilUnixMilliseconds - nowUnixMilliseconds);
}

export function canHit(stream: QuoteStreamMessage, side: ClientSide, nowUnixMilliseconds: number): boolean {
  return (
    allows(stream, "Hit") &&
    clientPriceOf(stream, side) !== null &&
    millisecondsLeftToHit(stream, nowUnixMilliseconds) > 0
  );
}

export function amountOf(wire: string | null): number {
  return wire === null ? Number.NaN : Number(wire);
}

const groupedThousands = /^\d{1,3}(,\d{3})+(\.\d+)?$/;

export function decimalNotationOf(typed: string, language: DeskLanguage): string | null {
  const withoutSpaces = typed.replace(/\s/g, "");
  if (language === "en") {
    if (!withoutSpaces.includes(",")) {
      return withoutSpaces;
    }
    return groupedThousands.test(withoutSpaces) ? withoutSpaces.replaceAll(",", "") : null;
  }
  return withoutSpaces.includes(",") && withoutSpaces.includes(".") ? null : withoutSpaces.replace(",", ".");
}

export function amountToWire(typed: string, language: DeskLanguage): string | null {
  const normalized = decimalNotationOf(typed, language);
  if (normalized === null || !/^\d+(\.\d+)?$/.test(normalized) || Number(normalized) <= 0) {
    return null;
  }
  return normalized.replace(/^0+(?=\d)/, "");
}

export function signedAmountToWire(typed: string, language: DeskLanguage): string | null {
  const normalized = typed.trim().replace("−", "-");
  const isNegative = normalized.startsWith("-");
  const magnitude = amountToWire(isNegative ? normalized.slice(1) : normalized, language);
  if (magnitude === null) {
    return null;
  }
  return isNegative ? `-${magnitude}` : magnitude;
}

export function manualPriceToWire(stream: QuoteStreamMessage, typed: string, language: DeskLanguage): string | null {
  return isStrategy(stream) ? signedAmountToWire(typed, language) : amountToWire(typed, language);
}

export function adjustedPricing(
  stream: QuoteStreamMessage,
  change: { halfSpreadInTicks?: number; skewInTicks?: number },
): { halfSpreadInTicks: number; skewInTicks: number } {
  return {
    halfSpreadInTicks: Math.max(1, stream.HalfSpreadInTicks + (change.halfSpreadInTicks ?? 0)),
    skewInTicks: Math.min(
      maximumSkewInTicks,
      Math.max(-maximumSkewInTicks, stream.SkewInTicks + (change.skewInTicks ?? 0)),
    ),
  };
}

export type DeskRefusal = "DeskHalted" | "QuantityTooLarge" | "TooManyOpenStreams" | "PremiumTooLarge";

const deskRefusals: readonly DeskRefusal[] = [
  "DeskHalted",
  "QuantityTooLarge",
  "TooManyOpenStreams",
  "PremiumTooLarge",
];

export function deskRefusalOf(reason: string): DeskRefusal | null {
  const refusal = reason.replace(/^Refused: /, "");
  return reason.startsWith("Refused: ") && (deskRefusals as readonly string[]).includes(refusal)
    ? (refusal as DeskRefusal)
    : null;
}

export type DeskQuotingMessage = Wire.DeskQuotingMessage;

export type BlotterChangesMessage = Refined<Wire.BlotterChangesMessage, { Changed: QuoteStreamMessage[] }>;

export function countdownFraction(millisecondsLeft: number, validForMilliseconds: number): number {
  if (validForMilliseconds <= 0) {
    return 0;
  }
  return Math.min(1, Math.max(0, millisecondsLeft / validForMilliseconds));
}

export function tradedAtOf(stream: QuoteStreamMessage): number | null {
  return stream.Decisions.findLast((decision) => decision.Kind === "Traded")?.AtUnixMilliseconds ?? null;
}
