import type { DeskLanguage } from "../i18n/deskLanguage";
import type { AutoPricingRuleMessage } from "../wire/deskWire.generated";
import { decimalNotationOf } from "./quoteStreams";

export type AutoPricingRuleRow = {
  key: number;
  clientTier: string;
  underlyingSymbol: string;
  minimumQuantity: string;
  halfSpreadInTicks: string;
  skewInTicks: string;
  minimumEdgeInTicks: string;
  minimumAbsoluteDelta: string;
  maximumAbsoluteDelta: string;
};

function textOf(value: number | null, language: DeskLanguage): string {
  if (value === null) {
    return "";
  }
  return language === "fr" ? String(value).replace(".", ",") : String(value);
}

export function rowOf(rule: AutoPricingRuleMessage, key: number, language: DeskLanguage): AutoPricingRuleRow {
  return {
    key,
    clientTier: rule.ClientTier ?? "",
    underlyingSymbol: rule.UnderlyingSymbol ?? "",
    minimumQuantity: textOf(Number(rule.MinimumQuantity), language),
    halfSpreadInTicks: String(rule.HalfSpreadInTicks),
    skewInTicks: String(rule.SkewInTicks),
    minimumEdgeInTicks: String(rule.MinimumEdgeInTicks),
    minimumAbsoluteDelta: textOf(rule.MinimumAbsoluteDelta, language),
    maximumAbsoluteDelta: textOf(rule.MaximumAbsoluteDelta, language),
  };
}

export function emptyRow(key: number): AutoPricingRuleRow {
  return {
    key,
    clientTier: "",
    underlyingSymbol: "",
    minimumQuantity: "0",
    halfSpreadInTicks: "1",
    skewInTicks: "0",
    minimumEdgeInTicks: "0",
    minimumAbsoluteDelta: "",
    maximumAbsoluteDelta: "",
  };
}

function wholeTicksOf(typed: string): number | null {
  const trimmed = typed.trim();
  return /^-?\d+$/.test(trimmed) ? Number(trimmed) : null;
}

function decimalOf(typed: string, language: DeskLanguage): string | null {
  const normalized = decimalNotationOf(typed, language);
  return normalized !== null && /^\d+(\.\d+)?$/.test(normalized) ? normalized : null;
}

function optionalDeltaOf(typed: string, language: DeskLanguage): number | null | undefined {
  if (typed.trim() === "") {
    return null;
  }
  const decimal = decimalOf(typed, language);
  return decimal === null ? undefined : Number(decimal);
}

export function ruleMessageOf(row: AutoPricingRuleRow, language: DeskLanguage): AutoPricingRuleMessage | null {
  const minimumQuantity = row.minimumQuantity.trim() === "" ? "0" : decimalOf(row.minimumQuantity, language);
  const halfSpread = wholeTicksOf(row.halfSpreadInTicks);
  const skew = wholeTicksOf(row.skewInTicks);
  const minimumEdge = wholeTicksOf(row.minimumEdgeInTicks);
  const minimumDelta = optionalDeltaOf(row.minimumAbsoluteDelta, language);
  const maximumDelta = optionalDeltaOf(row.maximumAbsoluteDelta, language);
  if (
    minimumQuantity === null ||
    halfSpread === null ||
    skew === null ||
    minimumEdge === null ||
    minimumDelta === undefined ||
    maximumDelta === undefined
  ) {
    return null;
  }
  const symbol = row.underlyingSymbol.trim().toUpperCase();
  const tier = row.clientTier.trim();
  return {
    ClientTier: tier === "" ? null : tier,
    UnderlyingSymbol: symbol === "" ? null : symbol,
    MinimumQuantity: minimumQuantity,
    HalfSpreadInTicks: halfSpread,
    SkewInTicks: skew,
    MinimumEdgeInTicks: minimumEdge,
    MinimumAbsoluteDelta: minimumDelta,
    MaximumAbsoluteDelta: maximumDelta,
  };
}

export function ruleMessagesOf(
  rows: readonly AutoPricingRuleRow[],
  language: DeskLanguage,
): AutoPricingRuleMessage[] | null {
  const messages = rows.map((row) => ruleMessageOf(row, language));
  return messages.every((message) => message !== null) ? (messages as AutoPricingRuleMessage[]) : null;
}
