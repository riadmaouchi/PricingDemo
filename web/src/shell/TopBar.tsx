import { LogOutIcon } from "lucide-react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import type { StreamStatus } from "../chains/useOptionChainStream";
import { antiForgeryHeaders } from "../gateway/gatewayRequests";
import type { DeskThemePreference } from "./deskTheme";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { ThemeSwitcher } from "./ThemeSwitcher";

export type DeskView =
  "chain" | "trades" | "quoteRequests" | "positions" | "sheets" | "parameters" | "markets" | "instruments";

export const allDeskViews: readonly DeskView[] = [
  "chain",
  "quoteRequests",
  "positions",
  "sheets",
  "parameters",
  "markets",
  "instruments",
];

export const traderOnlyViews: readonly DeskView[] = ["quoteRequests", "positions", "sheets", "parameters"];

async function signOut() {
  const response = await fetch("/bff/logout", {
    method: "POST",
    headers: antiForgeryHeaders,
    credentials: "same-origin",
    redirect: "manual",
  });
  window.location.assign(response.type === "opaqueredirect" ? "/" : response.url || "/");
}

function traderInitials(traderName: string): string {
  return (
    traderName
      .split(/\s+/)
      .map((part) => part[0] ?? "")
      .join("")
      .slice(0, 2)
      .toUpperCase() || "T"
  );
}

type TopBarProps = {
  traderName: string;
  status: StreamStatus;
  view: DeskView;
  availableViews?: readonly DeskView[];
  onViewChange: (view: DeskView) => void;
  themePreference: DeskThemePreference;
  onThemeChange: (preference: DeskThemePreference) => void;
  instrumentPicker: ReactNode;
};

const views: {
  view: DeskView;
  label:
    | "topBar.chainView"
    | "topBar.tradesView"
    | "topBar.quoteRequestsView"
    | "topBar.positionsView"
    | "topBar.sheetsView"
    | "topBar.parametersView"
    | "topBar.marketsView"
    | "topBar.referentialView";
}[] = [
  { view: "chain", label: "topBar.chainView" },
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
  status,
  view,
  availableViews = allDeskViews,
  onViewChange,
  themePreference,
  onThemeChange,
  instrumentPicker,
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
      <ToggleGroup
        type="single"
        value={view}
        onValueChange={(value) => {
          if (value) {
            onViewChange(value as DeskView);
          }
        }}
        aria-label={t("topBar.views")}
        className="view-tabs"
      >
        {views
          .filter((option) => availableViews.includes(option.view))
          .map((option) => (
            <ToggleGroupItem key={option.view} value={option.view} className="view-tab">
              {t(option.label)}
            </ToggleGroupItem>
          ))}
      </ToggleGroup>
      <span className="top-bar-spacer" />
      <Badge variant="secondary" className={`status-pill status-pill--${status}`}>
        <span className="status-dot" aria-hidden="true" />
        {t(`stream.${status}`)}
      </Badge>
      <LanguageSwitcher />
      <ThemeSwitcher preference={themePreference} onChange={onThemeChange} />
      <div className="trader">
        <span className="trader-avatar" aria-hidden="true">
          {traderInitials(traderName)}
        </span>
        <span className="trader-name">{traderName}</span>
        <Button variant="ghost" size="sm" onClick={() => void signOut()}>
          <LogOutIcon />
          {t("topBar.signOut")}
        </Button>
      </div>
    </header>
  );
}
