import { AccountMenu } from "@pricing/desk-kit/shell/AccountMenu";
import type { DeskThemePreference } from "@pricing/desk-kit/shell/deskTheme";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";

export type DeskView =
  | "station"
  | "chain"
  | "workspaces"
  | "trades"
  | "quoteRequests"
  | "positions"
  | "review"
  | "sheets"
  | "parameters"
  | "tokens"
  | "news"
  | "markets"
  | "instruments"
  | "operations";

export const allDeskViews: readonly DeskView[] = [
  "station",
  "workspaces",
  "chain",
  "quoteRequests",
  "positions",
  "review",
  "sheets",
  "parameters",
  "tokens",
  "news",
  "markets",
  "instruments",
  "operations",
];

export const traderOnlyViews: readonly DeskView[] = [
  "station",
  "workspaces",
  "quoteRequests",
  "positions",
  "review",
  "sheets",
  "parameters",
  "tokens",
  "news",
  "operations",
];

type TopBarProps = {
  traderName: string;
  themePreference: DeskThemePreference;
  onThemeChange: (preference: DeskThemePreference) => void;
  instrumentPicker: ReactNode;
  chainSlot?: (element: HTMLDivElement | null) => void;
  windowOpener?: ReactNode;
};

export const deskViewOptions = (
  [
    "station",
    "workspaces",
    "chain",
    "trades",
    "quoteRequests",
    "positions",
    "review",
    "sheets",
    "parameters",
    "tokens",
    "news",
    "markets",
    "instruments",
    "operations",
  ] as const satisfies readonly DeskView[]
).map((view) => ({ view, label: `deskViews.${view}` as const }));

export function TopBar({
  traderName,
  themePreference,
  onThemeChange,
  instrumentPicker,
  chainSlot,
  windowOpener,
}: Readonly<TopBarProps>) {
  const { t } = useTranslation();
  return (
    <header className="top-bar">
      <div className="brand">
        <span className="brand-mark" aria-hidden="true" />
        <span className="brand-name">{t("brand")}</span>
      </div>
      <div className="top-bar-instrument">{instrumentPicker}</div>
      {chainSlot ? <div className="top-bar-chain" ref={chainSlot} /> : <span className="top-bar-spacer" />}
      {windowOpener}
      <AccountMenu
        displayName={traderName}
        label={t("topBar.account", { name: traderName })}
        preference={themePreference}
        setPreference={onThemeChange}
      />
    </header>
  );
}
