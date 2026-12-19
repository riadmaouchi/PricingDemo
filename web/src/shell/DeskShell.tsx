import { lazy, type ReactNode, Suspense, useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { TooltipProvider } from "@/components/ui/tooltip";
import { ExpiryStrip } from "../chains/ExpiryStrip";
import { lastExpiredDateAt } from "../chains/expiryCalendar";
import { FavouriteTabs } from "../chains/FavouriteTabs";
import { isFavourite, useFavouriteChains } from "../chains/favouriteChains";
import { OptionChainBoard } from "../chains/OptionChainBoard";
import type { TraderBoard } from "../chains/traderBoard";
import { useFavouriteSpots } from "../chains/useFavouriteSpots";
import { type ChainSelection, useOptionChainStream } from "../chains/useOptionChainStream";
import { QuoteTicketsProvider } from "../quotes/quoteTickets";
import { canMakePrices, canRequestPrices, type SignedInTrader, useSignedInTrader } from "../session/useSignedInTrader";
import type { WidgetKind } from "../workspaces/workspaces";
import { isDarkDeskTheme, useDeskTheme } from "./deskTheme";
import { isPaletteShortcut } from "./paletteShortcut";
import { SidePanelPicker } from "./SidePanelPicker";
import { SignIn } from "./SignIn";
import { StatusBar } from "./StatusBar";
import { type DeskView, TopBar } from "./TopBar";
import { useDeskLayout } from "./useDeskLayout";
import { useNow } from "./useNow";

const UnderlyingPicker = lazy(() =>
  import("../chains/UnderlyingPicker").then((module) => ({ default: module.UnderlyingPicker })),
);
const Toaster = lazy(() => import("@/components/ui/sonner").then((module) => ({ default: module.Toaster })));
const ChainWorkspace = lazy(() => import("./ChainWorkspace").then((module) => ({ default: module.ChainWorkspace })));
const CommandPalette = lazy(() => import("./CommandPalette").then((module) => ({ default: module.CommandPalette })));
const WorkspaceHost = lazy(() =>
  import("../workspaces/WorkspaceHost").then((module) => ({ default: module.WorkspaceHost })),
);

const cockpitWidgets: readonly WidgetKind[] = ["chain", "sheets", "quoteRequests", "positions", "markets"];

const defaultUnderlyingSymbol = "BTC";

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
  riskStripOf: (user: SignedInTrader) => ReactNode;
};

export function DeskShell({
  availableViewsOf,
  firstViewOf = () => "chain",
  fullWidthViewOf,
  pricingParametersOf,
  riskStripOf,
}: Readonly<DeskShellProps>) {
  const { t } = useTranslation();
  const trader = useSignedInTrader();
  const { preference, theme, setPreference } = useDeskTheme();
  const [selection, setSelection] = useState<ChainSelection>({
    underlyingSymbol: defaultUnderlyingSymbol,
    expiryDate: "",
  });
  const [chosenView, setChosenView] = useState<DeskView | null>(rememberedView);
  const [isPaletteOpen, setIsPaletteOpen] = useState(false);
  useEffect(() => {
    const openPalette = (event: KeyboardEvent) => {
      if (isPaletteShortcut(event)) {
        event.preventDefault();
        setIsPaletteOpen(true);
      }
    };
    document.addEventListener("keydown", openPalette);
    return () => document.removeEventListener("keydown", openPalette);
  }, []);
  const setView = useCallback((next: DeskView) => {
    rememberView(next);
    setChosenView(next);
  }, []);
  const arrangesPanels = trader.data !== undefined && trader.data !== null && canMakePrices(trader.data);
  const { layout, change: changeLayout } = useDeskLayout(arrangesPanels);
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
  const chainBoard = (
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
  );
  return (
    <TooltipProvider>
      <QuoteTicketsProvider>
        <div className="terminal">
          {isPaletteOpen && (
            <Suspense fallback={null}>
              <CommandPalette
                isOpen={isPaletteOpen}
                onOpenChange={setIsPaletteOpen}
                availableViews={availableViews}
                onViewChange={setView}
              />
            </Suspense>
          )}
          <TopBar
            traderName={trader.data.displayName}
            status={shownStatus}
            view={shownView}
            availableViews={availableViews}
            onViewChange={setView}
            themePreference={preference}
            onThemeChange={setPreference}
            instrumentPicker={
              <Suspense fallback={<span className="client-picker-placeholder">{selection.underlyingSymbol}</span>}>
                <UnderlyingPicker
                  underlyingSymbol={selection.underlyingSymbol}
                  onPick={(underlyingSymbol) => setSelection({ underlyingSymbol, expiryDate: "" })}
                />
              </Suspense>
            }
          />
          <Suspense fallback={null}>{riskStripOf(trader.data)}</Suspense>
          {shownView === "workspaces" ? (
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
              <main className="terminal-main terminal-main--full">
                <Suspense fallback={<div className="grid-skeleton" />}>
                  <WorkspaceHost
                    besideTheChain={layout.sidePanel === "none" ? null : layout.sidePanel}
                    offeredKinds={cockpitWidgets}
                    renderWidget={(kind) =>
                      kind === "chain"
                        ? chainBoard
                        : fullWidthViewOf(kind as DeskView, board, selection.underlyingSymbol)
                    }
                  />
                </Suspense>
              </main>
            </>
          ) : shownView === "chain" ? (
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
              {arrangesPanels && (
                <SidePanelPicker
                  sidePanel={layout.sidePanel}
                  onSidePanel={(sidePanel) => changeLayout({ ...layout, sidePanel })}
                />
              )}
              <main className="terminal-main">
                {arrangesPanels && layout.sidePanel !== "none" ? (
                  <Suspense fallback={<div className="grid-skeleton" />}>
                    <ChainWorkspace
                      board={chainBoard}
                      side={
                        <Suspense fallback={<div className="grid-skeleton" />}>
                          {fullWidthViewOf(layout.sidePanel, board, selection.underlyingSymbol)}
                        </Suspense>
                      }
                      sidePanelPercent={layout.sidePanelPercent}
                      onSidePanelPercent={(sidePanelPercent) => changeLayout({ ...layout, sidePanelPercent })}
                    />
                  </Suspense>
                ) : (
                  chainBoard
                )}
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
          <Suspense fallback={null}>
            <Toaster theme={isDarkDeskTheme(theme) ? "dark" : "light"} position="bottom-right" />
          </Suspense>
        </div>
      </QuoteTicketsProvider>
    </TooltipProvider>
  );
}
