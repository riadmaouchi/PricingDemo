import { LogOutIcon } from "lucide-react";
import { lazy, Suspense, useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { ExpiryStrip } from "../chains/ExpiryStrip";
import { type ChainSelection, useOptionChainStream } from "../chains/useOptionChainStream";
import { QuoteTicketsProvider } from "../quotes/quoteTickets";
import { signOut } from "../session/signOut";
import { canRequestPrices, useSignedInTrader } from "../session/useSignedInTrader";
import { isDarkDeskTheme, useDeskTheme } from "../shell/deskTheme";
import { LanguageSwitcher } from "../shell/LanguageSwitcher";
import { SignIn } from "../shell/SignIn";
import { ThemeToggle } from "../shell/ThemeToggle";
import { useNow } from "../shell/useNow";
import type { WidgetKind } from "../workspaces/workspaces";
import { SimpleChain } from "./SimpleChain";

const OwnTrades = lazy(() => import("./OwnTrades").then((module) => ({ default: module.OwnTrades })));
const MarketsView = lazy(() => import("../desk/MarketsView").then((module) => ({ default: module.MarketsView })));
const UnderlyingPicker = lazy(() =>
  import("../chains/UnderlyingPicker").then((module) => ({ default: module.UnderlyingPicker })),
);
const Toaster = lazy(() => import("@/components/ui/sonner").then((module) => ({ default: module.Toaster })));

const WorkspaceHost = lazy(() =>
  import("../workspaces/WorkspaceHost").then((module) => ({ default: module.WorkspaceHost })),
);

export const clientSections = ["markets", "trade", "workspaces", "activity"] as const;

const clientWidgets: readonly WidgetKind[] = ["chain", "ownTrades", "markets"];
export type ClientSection = (typeof clientSections)[number];

const defaultUnderlyingSymbol = "BTC";

export function ClientShell() {
  const { t } = useTranslation();
  const client = useSignedInTrader();
  const { preference, theme, setPreference } = useDeskTheme("day");
  const [section, setSection] = useState<ClientSection>("trade");
  const [selection, setSelection] = useState<ChainSelection>({
    underlyingSymbol: defaultUnderlyingSymbol,
    expiryDate: "",
  });
  const followsAChain = section === "trade" || section === "workspaces";
  const streamedSelection = followsAChain && selection.expiryDate ? selection : null;
  const { board } = useOptionChainStream(streamedSelection);
  const now = useNow(1_000);
  const selectExpiry = useCallback((expiryDate: string) => setSelection((current) => ({ ...current, expiryDate })), []);
  const openNearestExpiryUnlessChosen = useCallback(
    (expiryDate: string) => setSelection((current) => (current.expiryDate ? current : { ...current, expiryDate })),
    [],
  );

  if (client.isLoading) {
    return <main className="splash">{t("signIn.loading")}</main>;
  }
  if (!client.data) {
    return <SignIn />;
  }

  return (
    <QuoteTicketsProvider>
      <div className="client-app">
        <header className="client-header">
          <span className="client-brand">
            <span className="brand-mark" aria-hidden="true">
              ◆
            </span>
            {t("client.brand")}
          </span>
          <nav aria-label={t("client.navigation")} className="client-nav">
            {clientSections.map((candidate) => (
              <button
                key={candidate}
                type="button"
                className="client-nav-item"
                aria-current={candidate === section ? "page" : undefined}
                onClick={() => setSection(candidate)}
              >
                {t(`client.sections.${candidate}`)}
              </button>
            ))}
          </nav>
          <span className="client-header-spacer" />
          <LanguageSwitcher />
          <ThemeToggle preference={preference} onChange={setPreference} />
          <span className="client-name">{client.data.displayName}</span>
          <Button variant="ghost" size="sm" onClick={() => void signOut()}>
            <LogOutIcon />
            {t("topBar.signOut")}
          </Button>
        </header>
        <main className="client-main">
          {section === "markets" && (
            <Suspense fallback={<div className="grid-skeleton" />}>
              <MarketsView underlyingSymbol={selection.underlyingSymbol} />
            </Suspense>
          )}
          {followsAChain && (
            <div className="client-trade-pickers">
              <Suspense fallback={<span className="client-picker-placeholder">{selection.underlyingSymbol}</span>}>
                <UnderlyingPicker
                  underlyingSymbol={selection.underlyingSymbol}
                  onPick={(underlyingSymbol) => setSelection({ underlyingSymbol, expiryDate: "" })}
                />
              </Suspense>
              <ExpiryStrip
                underlyingSymbol={selection.underlyingSymbol}
                expiryDate={selection.expiryDate}
                onSelect={selectExpiry}
                onNearestExpiry={openNearestExpiryUnlessChosen}
              />
            </div>
          )}
          {section === "trade" && (
            <section className="client-trade" aria-label={t("client.sections.trade")}>
              <SimpleChain board={board} now={now} canRequestPrices={canRequestPrices(client.data)} />
            </section>
          )}
          {section === "workspaces" && (
            <Suspense fallback={<div className="grid-skeleton" />}>
              <WorkspaceHost
                besideTheChain={null}
                offeredKinds={clientWidgets}
                renderWidget={(kind) => {
                  if (kind === "ownTrades") {
                    return <OwnTrades />;
                  }
                  if (kind === "markets") {
                    return <MarketsView underlyingSymbol={selection.underlyingSymbol} />;
                  }
                  return <SimpleChain board={board} now={now} canRequestPrices={canRequestPrices(client.data)} />;
                }}
              />
            </Suspense>
          )}
          {section === "activity" && (
            <Suspense fallback={<div className="grid-skeleton" />}>
              <OwnTrades />
            </Suspense>
          )}
        </main>
        <Suspense fallback={null}>
          <Toaster theme={isDarkDeskTheme(theme) ? "dark" : "light"} position="bottom-right" />
        </Suspense>
      </div>
    </QuoteTicketsProvider>
  );
}
