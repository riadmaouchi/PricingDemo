import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import type { WidgetKind } from "@pricing/desk-kit/workspaces/widgetKinds";
import type { TFunction } from "i18next";
import type { DeskView } from "./TopBar";

export function widgetTitleOf(t: TFunction, kind: WidgetKind): string {
  return [t(`workspaces.widgets.${kind}`), t("brand")].join(" · ");
}

export function panelTitleOf(t: TFunction, view: DeskView, selection: ChainSelection | null): string {
  const chain = view === "chain" && selection ? [selection.underlyingSymbol, selection.expiryDate] : [];
  return [...chain, t(`deskViews.${view}`), t("brand")].filter((part) => part !== "").join(" · ");
}
