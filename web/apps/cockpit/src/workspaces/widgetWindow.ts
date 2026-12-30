import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { type WidgetKind, widgetKinds } from "@pricing/desk-kit/workspaces/widgetKinds";
import { parse } from "regexparam";
import { matchRoute } from "wouter";
import { type WidgetGroup, widgetGroups } from "./widgetGroups";

const widgetPath = "/widget/:workspaceId/:kind/:link/:underlyingSymbol?/:expiryDate?";
const linkOfTheScreen = "screen";

const kindsReadBesideAnother: ReadonlySet<WidgetKind> = new Set<WidgetKind>(["openRequests", "ticket"]);

export type WidgetInAWindow = { workspaceId: string; kind: WidgetKind; group: WidgetGroup | null };

export const opensInAWindow = (kind: WidgetKind) => !kindsReadBesideAnother.has(kind);

export function widgetPathOf({ workspaceId, kind, group }: WidgetInAWindow, screen: ChainSelection): string {
  const chain = group === null ? [screen.underlyingSymbol, screen.expiryDate].filter((part) => part !== "") : [];
  return ["/widget", ...[workspaceId, kind, group ?? linkOfTheScreen, ...chain].map(encodeURIComponent)].join("/");
}

export function widgetAt(pathname: string): { widget: WidgetInAWindow; chain: ChainSelection | null } | null {
  const [isWidget, params] = matchRoute(parse, widgetPath, pathname);
  if (!isWidget) {
    return null;
  }
  const named: Readonly<Record<string, string | undefined>> = params;
  const kind = widgetKinds.find((known) => known === named.kind);
  const group = widgetGroups.find((known) => known === named.link) ?? null;
  if (!named.workspaceId || kind === undefined || !opensInAWindow(kind)) {
    return null;
  }
  if (group === null && named.link !== linkOfTheScreen) {
    return null;
  }
  const { underlyingSymbol, expiryDate = "" } = named;
  return {
    widget: { workspaceId: named.workspaceId, kind, group },
    chain: underlyingSymbol ? { underlyingSymbol, expiryDate } : null,
  };
}
