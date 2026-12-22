import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { parse } from "regexparam";
import { matchRoute } from "wouter";

export const clientSections = ["markets", "trade", "portfolio", "workspaces", "activity"] as const;
export type ClientSection = (typeof clientSections)[number];

const tradePath = "/trade/:underlyingSymbol?/:expiryDate?";

export type ClientLocation = { section: ClientSection | null; selection: ChainSelection | null };

export function clientPathOf(section: ClientSection, selection: ChainSelection): string {
  if (section !== "trade") {
    return `/${section}`;
  }
  const segments = selection.underlyingSymbol
    ? [selection.underlyingSymbol, ...(selection.expiryDate ? [selection.expiryDate] : [])]
    : [];
  return ["/trade", ...segments.map(encodeURIComponent)].join("/");
}

export function clientLocationOf(pathname: string): ClientLocation {
  const [isTrade, trade] = matchRoute(parse, tradePath, pathname);
  if (isTrade) {
    const underlyingSymbol = trade.underlyingSymbol?.toUpperCase();
    return {
      section: "trade",
      selection: underlyingSymbol ? { underlyingSymbol, expiryDate: trade.expiryDate ?? "" } : null,
    };
  }
  const section = clientSections.find((candidate) => matchRoute(parse, `/${candidate}`, pathname)[0]);
  return { section: section ?? null, selection: null };
}
