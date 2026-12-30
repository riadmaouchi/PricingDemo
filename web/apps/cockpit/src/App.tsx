import { canMakePrices, type SignedInTrader } from "@pricing/desk-kit/session/useSignedInTrader";
import { lazy, Suspense } from "react";
import { Router } from "wouter";
import { DeskShell, type FullWidthViewOf } from "./shell/DeskShell";
import { panelWindowBaseOf } from "./shell/panelWindowAddress";
import { allDeskViews, traderOnlyViews } from "./shell/TopBar";

const DeskPositions = lazy(() =>
  import("./positions/DeskPositions").then((module) => ({ default: module.DeskPositions })),
);
const InstrumentsBrowser = lazy(() =>
  import("./instruments/InstrumentsBrowser").then((module) => ({ default: module.InstrumentsBrowser })),
);
const ParametersAndMarksView = lazy(() =>
  import("./parameters/ParametersAndMarksView").then((module) => ({ default: module.ParametersAndMarksView })),
);
const PricingParametersPanel = lazy(() =>
  import("./chains/PricingParametersPanel").then((module) => ({ default: module.PricingParametersPanel })),
);
const FullSheetView = lazy(() =>
  import("./sheets/FullSheetView").then((module) => ({ default: module.FullSheetView })),
);
const PanelWindowCompanion = lazy(() =>
  import("./shell/PanelWindowCompanion").then((module) => ({ default: module.PanelWindowCompanion })),
);
const RiskStrip = lazy(() => import("./quotes/RiskStrip").then((module) => ({ default: module.RiskStrip })));
const SourcedMarketsView = lazy(() =>
  import("./markets/SourcedMarketsView").then((module) => ({ default: module.SourcedMarketsView })),
);
const MarketNewsView = lazy(() =>
  import("./news/MarketNewsView").then((module) => ({ default: module.MarketNewsView })),
);
const TokenLedgerView = lazy(() =>
  import("./tokens/TokenLedgerView").then((module) => ({ default: module.TokenLedgerView })),
);
const NextEventBanner = lazy(() =>
  import("./news/NextEventBanner").then((module) => ({ default: module.NextEventBanner })),
);
const TradingStation = lazy(() =>
  import("./station/TradingStation").then((module) => ({ default: module.TradingStation })),
);
const DeskWorkspaces = lazy(() =>
  import("./workspaces/DeskWorkspaces").then((module) => ({ default: module.DeskWorkspaces })),
);
const ReviewView = lazy(() => import("./review/ReviewView").then((module) => ({ default: module.ReviewView })));
const OperationsView = lazy(() =>
  import("./operations/OperationsView").then((module) => ({ default: module.OperationsView })),
);
const RequestsView = lazy(() => import("./quotes/RequestsView").then((module) => ({ default: module.RequestsView })));

const cockpitViewOf = (
  isPanelWindow: boolean,
  ...[view, board, underlyingSymbol, openChain]: Parameters<FullWidthViewOf>
) => {
  switch (view) {
    case "quoteRequests":
      return <RequestsView isBelowTheRiskStrip={!isPanelWindow} />;
    case "positions":
      return <DeskPositions board={board} />;
    case "review":
      return <ReviewView />;
    case "sheets":
      return <FullSheetView />;
    case "parameters":
      return <ParametersAndMarksView onOpenChain={openChain} />;
    case "operations":
      return <OperationsView underlyingSymbol={underlyingSymbol} />;
    case "tokens":
      return <TokenLedgerView />;
    case "news":
      return <MarketNewsView underlyingSymbol={underlyingSymbol} />;
    case "markets":
      return <SourcedMarketsView underlyingSymbol={underlyingSymbol} />;
    default:
      return <InstrumentsBrowser />;
  }
};

function viewsOf(user: SignedInTrader) {
  return allDeskViews.filter((view) => canMakePrices(user) || !traderOnlyViews.includes(view));
}

function firstViewOf(user: SignedInTrader) {
  return canMakePrices(user) ? "quoteRequests" : "chain";
}

function riskStripOf(user: SignedInTrader, hedgesAreInTheView: boolean) {
  return canMakePrices(user) ? (
    <>
      <NextEventBanner />
      <RiskStrip leavesHedgesToTheStation={hedgesAreInTheView} />
    </>
  ) : null;
}

function companionOf(user: SignedInTrader) {
  return <PanelWindowCompanion reportsPresence={canMakePrices(user)} />;
}

function pricingParametersOf(underlyingSymbol: string, expiryDate: string) {
  return (
    <Suspense fallback={<div className="grid-skeleton" />}>
      <PricingParametersPanel underlyingSymbol={underlyingSymbol} expiryDate={expiryDate} />
    </Suspense>
  );
}

export function App() {
  const windowBase = panelWindowBaseOf(window.location.pathname);
  const isPanelWindow = windowBase !== "";
  return (
    <Router base={windowBase}>
      <DeskShell
        availableViewsOf={viewsOf}
        firstViewOf={firstViewOf}
        fullWidthViewOf={(...view) => cockpitViewOf(isPanelWindow, ...view)}
        pricingParametersOf={pricingParametersOf}
        stationOf={(market) => <TradingStation {...market} />}
        workspacesOf={(market) => (
          <DeskWorkspaces
            {...market}
            isBelowTheRiskStrip={!isPanelWindow}
            otherWidgetOf={(kind) =>
              kind === "positions" ? (
                <DeskPositions board={market.board} />
              ) : (
                <SourcedMarketsView underlyingSymbol={market.underlyingSymbol} />
              )
            }
          />
        )}
        riskStripOf={isPanelWindow ? companionOf : riskStripOf}
        isPanelWindow={isPanelWindow}
      />
    </Router>
  );
}
