import { lazy, Suspense, useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Toaster } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { ExpiryStrip } from "./chains/ExpiryStrip";
import { lastExpiredDateAt } from "./chains/expiryCalendar";
import { FavouriteTabs } from "./chains/FavouriteTabs";
import { isFavourite, useFavouriteChains } from "./chains/favouriteChains";
import { OptionChainBoard } from "./chains/OptionChainBoard";
import type { TraderBoard } from "./chains/traderBoard";
import { UnderlyingPicker } from "./chains/UnderlyingPicker";
import { useFavouriteSpots } from "./chains/useFavouriteSpots";
import { type ChainSelection, useOptionChainStream } from "./chains/useOptionChainStream";
import { MarketsView } from "./desk/MarketsView";
import { InstrumentsBrowser } from "./instruments/InstrumentsBrowser";
import { QuoteTicketsProvider } from "./quotes/quoteTickets";
import { canMakePrices, canRequestPrices, signInLocation, useSignedInTrader } from "./session/useSignedInTrader";
import { useDeskClock } from "./shell/deskClock";
import { isDarkDeskTheme, useDeskTheme } from "./shell/deskTheme";
import { StatusBar } from "./shell/StatusBar";
import { allDeskViews, type DeskView, TopBar, traderOnlyViews } from "./shell/TopBar";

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

const DeskPositions = lazy(() =>
  import("./positions/DeskPositions").then((module) => ({ default: module.DeskPositions })),
);
const ParametersAndMarksView = lazy(() =>
  import("./parameters/ParametersAndMarksView").then((module) => ({ default: module.ParametersAndMarksView })),
);
const QuoteBlotter = lazy(() => import("./quotes/QuoteBlotter").then((module) => ({ default: module.QuoteBlotter })));

function FullWidthView({
  view,
  board,
  underlyingSymbol,
}: Readonly<{ view: DeskView; board: TraderBoard | null; underlyingSymbol: string }>) {
  switch (view) {
    case "quoteRequests":
      return <QuoteBlotter />;
    case "positions":
      return <DeskPositions board={board} />;
    case "parameters":
      return <ParametersAndMarksView />;
    case "markets":
      return <MarketsView underlyingSymbol={underlyingSymbol} />;
    default:
      return <InstrumentsBrowser />;
  }
}

export function App() {
  const { t } = useTranslation();
  const trader = useSignedInTrader();
  const { preference, theme, setPreference } = useDeskTheme();
  const [selection, setSelection] = useState<ChainSelection>({
    underlyingSymbol: defaultUnderlyingSymbol,
    expiryDate: "",
  });
  const [view, setView] = useState<DeskView>("chain");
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
  const isTrader = canMakePrices(trader.data);
  const availableViews = allDeskViews.filter((candidate) => isTrader || !traderOnlyViews.includes(candidate));
  const shownView = availableViews.includes(view) ? view : "chain";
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
                <FullWidthView view={shownView} board={board} underlyingSymbol={selection.underlyingSymbol} />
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
