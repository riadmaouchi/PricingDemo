import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { parse } from "regexparam";
import { matchRoute } from "wouter";
import { type WidgetInAWindow, widgetAt } from "../workspaces/widgetWindow";
import type { DeskView } from "./TopBar";

const chainPath = "/chain/:underlyingSymbol?/:expiryDate?";

const pathOfView: Readonly<Record<Exclude<DeskView, "chain">, string>> = {
  station: "/station",
  workspaces: "/workspaces",
  trades: "/trades",
  quoteRequests: "/requests",
  positions: "/positions",
  review: "/review",
  sheets: "/sheets",
  parameters: "/parameters",
  tokens: "/tokens",
  news: "/news",
  markets: "/markets",
  instruments: "/referential",
  operations: "/operations",
};

function chainPathOf(selection: ChainSelection): string {
  const segments = selection.underlyingSymbol
    ? [selection.underlyingSymbol, ...(selection.expiryDate ? [selection.expiryDate] : [])]
    : [];
  return ["/chain", ...segments.map(encodeURIComponent)].join("/");
}

export type DeskLocation = { view: DeskView | null; selection: ChainSelection | null; widget?: WidgetInAWindow };

export function deskPathOf(view: DeskView, selection: ChainSelection): string {
  if (view !== "chain") {
    return pathOfView[view];
  }
  return chainPathOf(selection);
}

export function deskLocationOf(pathname: string): DeskLocation {
  const [isChain, chain] = matchRoute(parse, chainPath, pathname);
  if (isChain) {
    const underlyingSymbol = chain.underlyingSymbol?.toUpperCase();
    return {
      view: "chain",
      selection: underlyingSymbol ? { underlyingSymbol, expiryDate: chain.expiryDate ?? "" } : null,
    };
  }
  const shown = widgetAt(pathname);
  if (shown !== null) {
    return { view: "workspaces", selection: shown.chain, widget: shown.widget };
  }
  const view = (Object.keys(pathOfView) as Exclude<DeskView, "chain">[]).find(
    (candidate) => matchRoute(parse, pathOfView[candidate], pathname)[0],
  );
  return { view: view ?? null, selection: null };
}
