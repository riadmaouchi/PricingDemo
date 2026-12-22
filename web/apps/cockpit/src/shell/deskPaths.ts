import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { generatePath, matchPath } from "react-router";
import type { DeskView } from "./TopBar";

const chainPath = "/chain/:underlyingSymbol?/:expiryDate?";

const pathOfView: Readonly<Record<Exclude<DeskView, "chain">, string>> = {
  workspaces: "/workspaces",
  trades: "/trades",
  quoteRequests: "/requests",
  positions: "/positions",
  sheets: "/sheets",
  parameters: "/parameters",
  markets: "/markets",
  instruments: "/referential",
};

export type DeskLocation = { view: DeskView | null; selection: ChainSelection | null };

export function deskPathOf(view: DeskView, selection: ChainSelection): string {
  if (view !== "chain") {
    return pathOfView[view];
  }
  return generatePath(chainPath, {
    underlyingSymbol: selection.underlyingSymbol || null,
    expiryDate: selection.underlyingSymbol && selection.expiryDate ? selection.expiryDate : null,
  });
}

export function deskLocationOf(pathname: string): DeskLocation {
  const chain = matchPath(chainPath, pathname);
  if (chain) {
    const underlyingSymbol = chain.params.underlyingSymbol?.toUpperCase();
    return {
      view: "chain",
      selection: underlyingSymbol ? { underlyingSymbol, expiryDate: chain.params.expiryDate ?? "" } : null,
    };
  }
  const view = (Object.keys(pathOfView) as Exclude<DeskView, "chain">[]).find(
    (candidate) => matchPath(pathOfView[candidate], pathname) !== null,
  );
  return { view: view ?? null, selection: null };
}
