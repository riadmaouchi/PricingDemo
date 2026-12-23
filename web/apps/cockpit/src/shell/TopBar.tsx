import { AccountMenu } from "@pricing/desk-kit/shell/AccountMenu";
import type { DeskThemePreference } from "@pricing/desk-kit/shell/deskTheme";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";

export type DeskView =
  | "chain"
  | "workspaces"
  | "trades"
  | "quoteRequests"
  | "positions"
  | "sheets"
  | "parameters"
  | "markets"
  | "instruments";

export const allDeskViews: readonly DeskView[] = [
  "chain",
  "workspaces",
  "quoteRequests",
  "positions",
  "sheets",
  "parameters",
  "markets",
  "instruments",
];

export const traderOnlyViews: readonly DeskView[] = [
  "workspaces",
  "quoteRequests",
  "positions",
  "sheets",
  "parameters",
];

type TopBarProps = {
  traderName: string;
  themePreference: DeskThemePreference;
  onThemeChange: (preference: DeskThemePreference) => void;
  instrumentPicker: ReactNode;
  chainSlot?: (element: HTMLDivElement | null) => void;
};

export const deskViewOptions: {
  view: DeskView;
  label:
    | "topBar.chainView"
    | "topBar.tradesView"
    | "topBar.quoteRequestsView"
    | "topBar.positionsView"
    | "topBar.sheetsView"
    | "topBar.parametersView"
    | "topBar.marketsView"
    | "topBar.referentialView"
    | "topBar.workspacesView";
}[] = [
  { view: "chain", label: "topBar.chainView" },
  { view: "workspaces", label: "topBar.workspacesView" },
  { view: "trades", label: "topBar.tradesView" },
  { view: "quoteRequests", label: "topBar.quoteRequestsView" },
  { view: "positions", label: "topBar.positionsView" },
  { view: "sheets", label: "topBar.sheetsView" },
  { view: "parameters", label: "topBar.parametersView" },
  { view: "markets", label: "topBar.marketsView" },
  { view: "instruments", label: "topBar.referentialView" },
];

export function TopBar({
  traderName,
  themePreference,
  onThemeChange,
  instrumentPicker,
  chainSlot,
}: Readonly<TopBarProps>) {
  const { t } = useTranslation();
  return (
    <header className="top-bar">
      <div className="brand">
        <span className="brand-mark" aria-hidden="true">
          ◆
        </span>
        <span className="brand-name">{t("brand")}</span>
      </div>
      <div className="top-bar-instrument">{instrumentPicker}</div>
      {chainSlot ? <div className="top-bar-chain" ref={chainSlot} /> : <span className="top-bar-spacer" />}
      <AccountMenu
        displayName={traderName}
        label={t("topBar.account", { name: traderName })}
        preference={themePreference}
        setPreference={onThemeChange}
      />
    </header>
  );
}
