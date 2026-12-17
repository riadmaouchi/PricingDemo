import { LogOutIcon } from "lucide-react";
import { lazy, Suspense, useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Toaster } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { ExpiryStrip } from "../chains/ExpiryStrip";
import { OptionChainBoard } from "../chains/OptionChainBoard";
import { UnderlyingPicker } from "../chains/UnderlyingPicker";
import { type ChainSelection, useOptionChainStream } from "../chains/useOptionChainStream";
import { MarketsView } from "../desk/MarketsView";
import { QuoteTicketsProvider } from "../quotes/quoteTickets";
import { signOut } from "../session/signOut";
import { canRequestPrices, useSignedInTrader } from "../session/useSignedInTrader";
import { isDarkDeskTheme, useDeskTheme } from "../shell/deskTheme";
import { LanguageSwitcher } from "../shell/LanguageSwitcher";
import { SignIn } from "../shell/SignIn";
import { ThemeToggle } from "../shell/ThemeToggle";
import { useNow } from "../shell/useNow";

const OwnTrades = lazy(() => import("./OwnTrades").then((module) => ({ default: module.OwnTrades })));

export const clientSections = ["markets", "trade", "activity"] as const;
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
  const streamedSelection = section === "trade" && selection.expiryDate ? selection : null;
  const { board, status } = useOptionChainStream(streamedSelection);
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
    <TooltipProvider>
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
            {section === "markets" && <MarketsView underlyingSymbol={selection.underlyingSymbol} />}
            {section === "trade" && (
              <section className="client-trade" aria-label={t("client.sections.trade")}>
                <div className="client-trade-pickers">
                  <UnderlyingPicker
                    underlyingSymbol={selection.underlyingSymbol}
                    onPick={(underlyingSymbol) => setSelection({ underlyingSymbol, expiryDate: "" })}
                  />
                  <ExpiryStrip
                    underlyingSymbol={selection.underlyingSymbol}
                    expiryDate={selection.expiryDate}
                    onSelect={selectExpiry}
                    onNearestExpiry={openNearestExpiryUnlessChosen}
                  />
                </div>
                <OptionChainBoard
                  board={board}
                  status={status}
                  now={now}
                  theme={theme}
                  isFavourite={false}
                  canRequestPrices={canRequestPrices(client.data)}
                  onToggleFavourite={() => undefined}
                />
              </section>
            )}
            {section === "activity" && (
              <Suspense fallback={<div className="grid-skeleton" />}>
                <OwnTrades />
              </Suspense>
            )}
          </main>
          <Toaster theme={isDarkDeskTheme(theme) ? "dark" : "light"} position="bottom-right" />
        </div>
      </QuoteTicketsProvider>
    </TooltipProvider>
  );
}
