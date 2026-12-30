import type { ChainFocus } from "@pricing/desk-kit/chains/chainFocus";
import { ExpiryStrip } from "@pricing/desk-kit/chains/ExpiryStrip";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useChainInTheAddress } from "@pricing/desk-kit/chains/useChainInTheAddress";
import {
  type ChainSelection,
  type ShownStreamStatus,
  type StreamStatus,
  useOptionChainStream,
} from "@pricing/desk-kit/chains/useOptionChainStream";
import { QuoteTicketsProvider } from "@pricing/desk-kit/quotes/quoteTickets";
import { signOut } from "@pricing/desk-kit/session/signOut";
import {
  canMakePrices,
  canRequestPrices,
  mayAskTheAssistant,
  type SignedInTrader,
  useSignedInTrader,
} from "@pricing/desk-kit/session/useSignedInTrader";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { isDarkDeskTheme, useDeskTheme } from "@pricing/desk-kit/shell/deskTheme";
import { SignIn } from "@pricing/desk-kit/shell/SignIn";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { lazy, type ReactNode, Suspense, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Redirect, useLocation } from "wouter";
import { useAssistantStatus } from "../assistant/useAssistantStatus";
import { ChainTopLineContext } from "../chains/chainTopLine";
import { FavouriteTabs } from "../chains/FavouriteTabs";
import { isFavourite, startOfTheHourAt, useFavouriteChains } from "../chains/favouriteChains";
import { OptionChainBoard } from "../chains/OptionChainBoard";
import { useFavouriteSpots } from "../chains/useFavouriteSpots";
import { useDesktopAgent } from "../interop/useDesktopAgent";
import type { NoteOfExpiry } from "../news/ExpiryEvents";
import type { WidgetInAWindow } from "../workspaces/widgetWindow";
import { ChainTabs } from "./ChainTabs";
import type { Companion } from "./companions";
import { DeskRail } from "./DeskRail";
import { deskLocationOf, deskPathOf } from "./deskPaths";
import { noShortcutPending, readShortcut } from "./deskShortcuts";
import { holdKey, isKeyHeld } from "./keysInUse";
import { SidePanelPicker } from "./SidePanelPicker";
import { StatusBar } from "./StatusBar";
import { type DeskView, TopBar } from "./TopBar";
import { useDeskLayout } from "./useDeskLayout";
import { useScreenDelays } from "./useScreenDelays";

const UnderlyingPicker = lazy(() =>
  import("@pricing/desk-kit/chains/UnderlyingPicker").then((module) => ({ default: module.UnderlyingPicker })),
);
const Toaster = lazy(() => import("@/components/ui/sonner").then((module) => ({ default: module.Toaster })));
const ChainWorkspace = lazy(() => import("./ChainWorkspace").then((module) => ({ default: module.ChainWorkspace })));
const CommandPalette = lazy(() => import("./CommandPalette").then((module) => ({ default: module.CommandPalette })));
const KeepOnTopButton = lazy(() => import("./KeepOnTopButton").then((module) => ({ default: module.KeepOnTopButton })));
const PanelWindowOpener = lazy(() =>
  import("./PanelWindowOpener").then((module) => ({ default: module.PanelWindowOpener })),
);
const ShortcutSheet = lazy(() => import("./ShortcutSheet").then((module) => ({ default: module.ShortcutSheet })));
const DeskAssistant = lazy(() =>
  import("../assistant/DeskAssistant").then((module) => ({ default: module.DeskAssistant })),
);
const ExpiryEvents = lazy(() => import("../news/ExpiryEvents").then((module) => ({ default: module.ExpiryEvents })));
const DeskInterop = lazy(() => import("../interop/DeskInterop").then((module) => ({ default: module.DeskInterop })));

const CompanionButtons = lazy(() => import("./DeskCompanion").then((module) => ({ default: module.CompanionButtons })));
const CompanionPanel = lazy(() => import("./DeskCompanion").then((module) => ({ default: module.CompanionPanel })));

const viewsOfOneChain: ReadonlySet<DeskView> = new Set(["station", "chain", "workspaces"]);

const defaultUnderlyingSymbol = "BTC";

const chainAddress = {
  chainOf: (pathname: string) => deskLocationOf(pathname).selection,
  pathOf: (selection: ChainSelection) => deskPathOf("chain", selection),
  isAddressed: (pathname: string) => deskLocationOf(pathname).view === "chain",
  firstChain: { underlyingSymbol: defaultUnderlyingSymbol, expiryDate: "" },
};

export type FullWidthViewOf = (
  view: DeskView,
  board: TraderBoard | null,
  underlyingSymbol: string,
  openChain: (chain: ChainSelection) => void,
) => ReactNode;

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

export type ShownChain = { selection: ChainSelection | null; board: TraderBoard | null; status: StreamStatus };

export type StationMarket = {
  chainOf: (focus: ChainFocus | null, shown?: ShownChain) => ReactNode;
  board: TraderBoard | null;
  underlyingSymbol: string;
  followChain: (chain: ChainSelection) => void;
};

export type WorkspaceMarket = StationMarket & {
  theme: string;
  widget: WidgetInAWindow | null;
  onHedgesShown: (areShown: boolean) => void;
};

type DeskShellProps = {
  availableViewsOf: (user: SignedInTrader) => readonly DeskView[];
  firstViewOf?: (user: SignedInTrader) => DeskView;
  fullWidthViewOf: FullWidthViewOf;
  pricingParametersOf?: (underlyingSymbol: string, expiryDate: string) => ReactNode;
  stationOf?: (market: StationMarket) => ReactNode;
  workspacesOf?: (market: WorkspaceMarket) => ReactNode;
  riskStripOf: (user: SignedInTrader, hedgesAreInTheView: boolean) => ReactNode;
  isPanelWindow?: boolean;
};

export function DeskShell({
  availableViewsOf,
  firstViewOf = () => "chain",
  fullWidthViewOf,
  pricingParametersOf,
  stationOf,
  workspacesOf,
  riskStripOf,
  isPanelWindow = false,
}: Readonly<DeskShellProps>) {
  const { t } = useTranslation();
  const trader = useSignedInTrader();
  const { preference, theme, setPreference } = useDeskTheme();
  const [pathname, navigate] = useLocation();
  const { view: viewOfTheAddress, widget: widgetOfTheAddress } = deskLocationOf(pathname);
  const shownWidget = isPanelWindow ? (widgetOfTheAddress ?? null) : null;
  const followsAColour = shownWidget !== null && shownWidget.group !== null;
  const [selection, setSelection] = useChainInTheAddress(chainAddress);
  const [areHedgesInTheWorkspace, setAreHedgesInTheWorkspace] = useState(false);
  const [isPaletteOpen, setIsPaletteOpen] = useState(false);
  const [companion, setCompanion] = useState<Companion | null>(null);
  const [areShortcutsShown, setAreShortcutsShown] = useState(false);
  const [chainSlot, setChainSlot] = useState<HTMLElement | null>(null);
  const chainTopLine = useMemo(() => ({ slot: chainSlot }), [chainSlot]);
  const setView = useCallback(
    (next: DeskView) => {
      if (!isPanelWindow) {
        rememberView(next);
      }
      navigate(deskPathOf(next, selection));
    },
    [navigate, selection, isPanelWindow],
  );
  const desktopAgent = useDesktopAgent();
  const clock = useDeskClock();
  const shortcutViews = useRef<readonly DeskView[]>([]);
  useEffect(() => {
    let state = noShortcutPending;
    const followShortcuts = (event: KeyboardEvent) => {
      if (isKeyHeld(event)) {
        return;
      }
      const read = readShortcut(state, event, clock.now(), shortcutViews.current);
      state = read.state;
      if (read.command === null) {
        return;
      }
      event.preventDefault();
      holdKey(event);
      if (read.command.kind === "palette") {
        setIsPaletteOpen(true);
      } else if (read.command.kind === "shortcuts") {
        setAreShortcutsShown(true);
      } else {
        setView(read.command.view);
      }
    };
    document.addEventListener("keydown", followShortcuts, true);
    return () => document.removeEventListener("keydown", followShortcuts, true);
  }, [clock, setView]);
  const arrangesPanels = trader.data !== undefined && trader.data !== null && canMakePrices(trader.data);
  const { layout, change: changeLayout } = useDeskLayout(arrangesPanels);
  const offersAssistant = useAssistantStatus(mayAskTheAssistant(trader.data)) !== null;
  const shownCompanion = companion === "assistant" && !offersAssistant ? null : companion;
  const mayStandBesideTheChain = offersAssistant && shownCompanion !== "assistant";
  const sidePanel = layout.sidePanel === "assistant" && !mayStandBesideTheChain ? "none" : layout.sidePanel;
  const streamedSelection = selection.expiryDate ? selection : null;
  const { board, status } = useOptionChainStream(streamedSelection);
  useScreenDelays(board);
  const now = useNow(1_000);
  const { favourites, toggle: toggleFavourite } = useFavouriteChains(startOfTheHourAt(now));
  const favouriteSpots = useFavouriteSpots(favourites);
  const followedChains = streamedSelection === null ? favourites : [streamedSelection, ...favourites];
  const openChain = useCallback(
    (chain: ChainSelection) => {
      setSelection(chain);
      if (!isPanelWindow) {
        rememberView("chain");
      }
      navigate(deskPathOf("chain", chain));
    },
    [navigate, isPanelWindow],
  );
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

  const shownStatus: ShownStreamStatus = streamedSelection ? status : "noChain";
  const availableViews = availableViewsOf(trader.data);
  const view = viewOfTheAddress ?? rememberedView() ?? firstViewOf(trader.data);
  const shownView = availableViews.includes(view) ? view : "chain";
  const reachableViews = isPanelWindow ? [shownView] : availableViews;
  shortcutViews.current = reachableViews;
  if (viewOfTheAddress !== shownView) {
    return <Redirect to={deskPathOf(shownView, selection)} replace />;
  }
  const boardHostProps = pricingParametersOf ? { pricingParametersOf } : {};
  const deskChain: ShownChain = { selection: streamedSelection, board, status };
  const chainBoardWith = (focus: ChainFocus | null, shown = deskChain) => (
    <OptionChainBoard
      board={shown.board}
      status={shown.status}
      now={now}
      theme={theme}
      isFavourite={shown.selection !== null && isFavourite(favourites, shown.selection)}
      canRequestPrices={focus === null && canRequestPrices(trader.data)}
      focus={focus}
      {...boardHostProps}
      besideTheChain={
        shownView === "chain" && arrangesPanels ? (
          <SidePanelPicker
            sidePanel={sidePanel}
            offersAssistant={offersAssistant}
            onSidePanel={(chosen) => changeLayout({ ...layout, sidePanel: chosen })}
          />
        ) : null
      }
      onToggleFavourite={() => {
        if (shown.selection) {
          toggleFavourite(shown.selection);
        }
      }}
    />
  );
  const stationMarket: StationMarket = {
    chainOf: chainBoardWith,
    board,
    underlyingSymbol: selection.underlyingSymbol,
    followChain: setSelection,
  };
  const expiryStripWith = (noteOf?: NoteOfExpiry) => (
    <ExpiryStrip
      underlyingSymbol={selection.underlyingSymbol}
      expiryDate={selection.expiryDate}
      onSelect={selectExpiry}
      onNearestExpiry={openNearestExpiryUnlessChosen}
      {...(noteOf ? { noteOf } : {})}
    />
  );
  return (
    <QuoteTicketsProvider>
      <ChainTopLineContext.Provider value={chainTopLine}>
        <div className="desk-frame">
          {!isPanelWindow && <DeskRail view={shownView} availableViews={availableViews} onViewChange={setView} />}
          {!isPanelWindow && desktopAgent !== null && (
            <Suspense fallback={null}>
              <DeskInterop
                agent={desktopAgent}
                underlyingSymbol={selection.underlyingSymbol}
                onInstrument={setSelection}
                onOpenChain={openChain}
              />
            </Suspense>
          )}
          <div className="terminal">
            {isPaletteOpen && (
              <Suspense fallback={null}>
                <CommandPalette
                  isOpen={isPaletteOpen}
                  onOpenChange={setIsPaletteOpen}
                  availableViews={reachableViews}
                  onViewChange={setView}
                  favourites={favourites}
                  onChainChange={setSelection}
                  underlyingSymbol={selection.underlyingSymbol}
                  onShowShortcuts={() => setAreShortcutsShown(true)}
                  onSignOut={() => void signOut()}
                />
              </Suspense>
            )}
            {areShortcutsShown && (
              <Suspense fallback={null}>
                <ShortcutSheet
                  isOpen={areShortcutsShown}
                  onOpenChange={setAreShortcutsShown}
                  availableViews={reachableViews}
                />
              </Suspense>
            )}
            <TopBar
              traderName={trader.data.displayName}
              themePreference={preference}
              onThemeChange={setPreference}
              chainSlot={setChainSlot}
              windowOpener={
                <Suspense fallback={null}>
                  {arrangesPanels && !isPanelWindow && (
                    <CompanionButtons shown={shownCompanion} offersAssistant={offersAssistant} onShow={setCompanion} />
                  )}
                  {isPanelWindow ? <KeepOnTopButton /> : <PanelWindowOpener view={shownView} selection={selection} />}
                </Suspense>
              }
              instrumentPicker={
                followsAColour ? null : (
                  <Suspense fallback={<span className="client-picker-placeholder">{selection.underlyingSymbol}</span>}>
                    <UnderlyingPicker
                      underlyingSymbol={selection.underlyingSymbol}
                      onPick={(underlyingSymbol) => setSelection({ underlyingSymbol, expiryDate: "" })}
                    />
                  </Suspense>
                )
              }
            />
            <Suspense fallback={null}>
              {riskStripOf(trader.data, shownView === "station" || areHedgesInTheWorkspace)}
            </Suspense>
            {viewsOfOneChain.has(shownView) && !followsAColour && (
              <ChainTabs>
                <FavouriteTabs
                  favourites={favourites}
                  current={selection}
                  spots={favouriteSpots}
                  onOpen={setSelection}
                  onRemove={toggleFavourite}
                />
                {arrangesPanels ? (
                  <Suspense fallback={expiryStripWith()}>
                    <ExpiryEvents underlyingSymbol={selection.underlyingSymbol}>{expiryStripWith}</ExpiryEvents>
                  </Suspense>
                ) : (
                  expiryStripWith()
                )}
              </ChainTabs>
            )}
            {shownView === "workspaces" && (
              <main className="terminal-main terminal-main--full">
                <Suspense fallback={<div className="grid-skeleton" />}>
                  {workspacesOf?.({
                    ...stationMarket,
                    theme,
                    widget: shownWidget,
                    onHedgesShown: setAreHedgesInTheWorkspace,
                  })}
                </Suspense>
              </main>
            )}
            {shownView === "chain" && (
              <main className="terminal-main">
                {arrangesPanels && sidePanel !== "none" ? (
                  <Suspense fallback={<div className="grid-skeleton" />}>
                    <ChainWorkspace
                      board={chainBoardWith(null)}
                      side={
                        <Suspense fallback={<div className="grid-skeleton" />}>
                          {sidePanel === "assistant" ? (
                            <DeskAssistant chains={followedChains} />
                          ) : (
                            fullWidthViewOf(sidePanel, board, selection.underlyingSymbol, openChain)
                          )}
                        </Suspense>
                      }
                      sidePanelPercent={layout.sidePanelPercent}
                      onSidePanelPercent={(sidePanelPercent) => changeLayout({ ...layout, sidePanelPercent })}
                    />
                  </Suspense>
                ) : (
                  chainBoardWith(null)
                )}
              </main>
            )}
            {shownView === "station" && (
              <main className="terminal-main">
                <Suspense fallback={<div className="grid-skeleton" />}>{stationOf?.(stationMarket)}</Suspense>
              </main>
            )}
            {!viewsOfOneChain.has(shownView) && (
              <main className="terminal-main terminal-main--full">
                <Suspense fallback={<div className="grid-skeleton" />}>
                  {fullWidthViewOf(shownView, board, selection.underlyingSymbol, openChain)}
                </Suspense>
              </main>
            )}
            <StatusBar
              status={shownStatus}
              board={shownView === "chain" || shownView === "station" ? board : null}
              now={now}
              underlyingSymbol={selection.underlyingSymbol}
              onOpenMarkets={() => setView("markets")}
            />
            <Suspense fallback={null}>
              <Toaster theme={isDarkDeskTheme(theme) ? "dark" : "light"} position="bottom-right" />
            </Suspense>
          </div>
          {arrangesPanels && !isPanelWindow && shownCompanion !== null && (
            <Suspense fallback={null}>
              <CompanionPanel
                shown={shownCompanion}
                underlyingSymbol={selection.underlyingSymbol}
                chains={followedChains}
                onClose={() => setCompanion(null)}
              />
            </Suspense>
          )}
        </div>
      </ChainTopLineContext.Provider>
    </QuoteTicketsProvider>
  );
}
