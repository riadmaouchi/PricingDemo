import type { DeskFormatters } from "./deskLanguage";

export type NamedOption = { underlyingSymbol: string; expiryDate: string; strike: number; right: string };

type NameFormatters = Pick<DeskFormatters, "expiry" | "strike">;

export function expiryNameOf(expiryDate: string, formatters: Pick<DeskFormatters, "expiry">): string {
  const expiry = new Date(`${expiryDate}T00:00:00Z`);
  return Number.isNaN(expiry.getTime()) ? expiryDate : formatters.expiry.format(expiry);
}

export function chainNameOf(
  underlyingSymbol: string,
  expiryDate: string,
  formatters: Pick<DeskFormatters, "expiry">,
): string {
  return `${underlyingSymbol} ${expiryNameOf(expiryDate, formatters)}`;
}

export function optionNameOf(option: NamedOption, formatters: NameFormatters): string {
  const right = option.right === "Put" ? "P" : "C";
  return `${chainNameOf(option.underlyingSymbol, option.expiryDate, formatters)} ${formatters.strike.format(option.strike)} ${right}`;
}
