import { type ReactNode, Suspense, useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Toaster } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { ExpiryStrip } from "../chains/ExpiryStrip";
import { lastExpiredDateAt } from "../chains/expiryCalendar";
import { FavouriteTabs } from "../chains/FavouriteTabs";
import { isFavourite, useFavouriteChains } from "../chains/favouriteChains";
import { OptionChainBoard } from "../chains/OptionChainBoard";
import type { TraderBoard } from "../chains/traderBoard";
import { UnderlyingPicker } from "../chains/UnderlyingPicker";
import { useFavouriteSpots } from "../chains/useFavouriteSpots";
import { type ChainSelection, useOptionChainStream } from "../chains/useOptionChainStream";
import { QuoteTicketsProvider } from "../quotes/quoteTickets";
import { canRequestPrices, type SignedInTrader, signInLocation, useSignedInTrader } from "../session/useSignedInTrader";
import { useDeskClock } from "./deskClock";
import { isDarkDeskTheme, useDeskTheme } from "./deskTheme";
import { StatusBar } from "./StatusBar";
import { type DeskView, TopBar } from "./TopBar";

const defaultUnderlyingSymbol = "BTC";

function useNow(refreshIntervalMilliseconds: number) {
  const clock = useDeskClock();
  const [now, setNow] = useState(() => clock.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(clock.now()), refreshIntervalMilliseconds);
    return () => clearInterval(timer);
  }, [clock, refreshIntervalMilliseconds]);
  return now;
}

function SignIn() {
  const { t } = useTranslation();
  return (
    <main className="splash">
      <div className="sign-in-card">
        <span className="brand-mark brand-mark--large">◆</span>
        <h1>{t("brand")}</h1>
        <p>{t("signIn.pitch")}</p>
        <a className="primary-button" href={signInLocation(window.location.pathname)}>
          {t("signIn.action")}
        </a>
      </div>
    </main>
  );
}

export type FullWidthViewOf = (view: DeskView, board: TraderBoard | null, underlyingSymbol: string) => ReactNode;

export const deskViewStorageKey = "pricing-desk-view";

function rememberedView(): DeskView | null {
  try {
    return (window.localStorage.getItem(deskViewStorageKey) as DeskView | null) ?? null;
  } catch {
    return null;
  }
}

function rememberView(view: DeskView) {
  try {
    window.localStorage.setItem(deskViewStorageKey, view);
  } catch {
    return;
  }
}

type DeskShellProps = {
  availableViewsOf: (user: SignedInTrader) => readonly DeskView[];
  firstViewOf?: (user: SignedInTrader) => DeskView;
  fullWidthViewOf: FullWidthViewOf;
  pricingParametersOf?: (underlyingSymbol: string, expiryDate: string) => ReactNode;
};

export function DeskShell({
  availableViewsOf,
  firstViewOf = () => "chain",
  fullWidthViewOf,
  pricingParametersOf,
}: Readonly<DeskShellProps>) {
  const { t } = useTranslation();
  const trader = useSignedInTrader();
  const { preference, theme, setPreference } = useDeskTheme();
  const [selection, setSelection] = useState<ChainSelection>({
    underlyingSymbol: defaultUnderlyingSymbol,
    expiryDate: "",
  });
  const [chosenView, setChosenView] = useState<DeskView | null>(rememberedView);
  const setView = useCallback((next: DeskView) => {
    rememberView(next);
    setChosenView(next);
  }, []);
  const streamedSelection = selection.expiryDate ? selection : null;
  const { board, status } = useOptionChainStream(streamedSelection);
  const now = useNow(1_000);
  const { favourites, toggle: toggleFavourite } = useFavouriteChains(lastExpiredDateAt(now));
  const favouriteSpots = useFavouriteSpots(favourites);
  const selectExpiry = useCallback((expiryDate: string) => setSelection((current) => ({ ...current, expiryDate })), []);
  const openNearestExpiryUnlessChosen = useCallback(
    (expiryDate: string) => setSelection((current) => (current.expiryDate ? current : { ...current, expiryDate })),
    [],
  );

  if (trader.isLoading) {
    return <main className="splash">{t("signIn.loading")}</main>;
  }

  if (!trader.data) {
    return <SignIn />;
  }

  const shownStatus = streamedSelection ? status : "disconnected";
  const availableViews = availableViewsOf(trader.data);
  const view = chosenView ?? firstViewOf(trader.data);
  const shownView = availableViews.includes(view) ? view : "chain";
  const boardHostProps = pricingParametersOf ? { pricingParametersOf } : {};
  return (
    <TooltipProvider>
      <QuoteTicketsProvider>
        <div className="terminal">
          <TopBar
            traderName={trader.data.displayName}
            status={shownStatus}
            view={shownView}
            availableViews={availableViews}
            onViewChange={setView}
            themePreference={preference}
            onThemeChange={setPreference}
            instrumentPicker={
              <UnderlyingPicker
                underlyingSymbol={selection.underlyingSymbol}
                onPick={(underlyingSymbol) => setSelection({ underlyingSymbol, expiryDate: "" })}
              />
            }
          />
          {shownView === "chain" ? (
            <>
              <FavouriteTabs
                favourites={favourites}
                current={selection}
                spots={favouriteSpots}
                onOpen={setSelection}
                onRemove={toggleFavourite}
              />
              <ExpiryStrip
                underlyingSymbol={selection.underlyingSymbol}
                expiryDate={selection.expiryDate}
                onSelect={selectExpiry}
                onNearestExpiry={openNearestExpiryUnlessChosen}
              />
              <main className="terminal-main">
                <OptionChainBoard
                  board={board}
                  status={status}
                  now={now}
                  theme={theme}
                  isFavourite={streamedSelection !== null && isFavourite(favourites, streamedSelection)}
                  canRequestPrices={canRequestPrices(trader.data)}
                  {...boardHostProps}
                  onToggleFavourite={() => {
                    if (streamedSelection) {
                      toggleFavourite(streamedSelection);
                    }
                  }}
                />
              </main>
            </>
          ) : (
            <main className="terminal-main terminal-main--full">
              <Suspense fallback={<div className="grid-skeleton" />}>
                {fullWidthViewOf(shownView, board, selection.underlyingSymbol)}
              </Suspense>
            </main>
          )}
          <StatusBar
            status={shownStatus}
            board={shownView === "chain" ? board : null}
            now={now}
            underlyingSymbol={selection.underlyingSymbol}
            onOpenMarkets={() => setView("markets")}
          />
          <Toaster theme={isDarkDeskTheme(theme) ? "dark" : "light"} position="bottom-right" />
        </div>
      </QuoteTicketsProvider>
    </TooltipProvider>
  );
}
