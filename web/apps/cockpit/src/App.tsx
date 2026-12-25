import { canMakePrices, type SignedInTrader } from "@pricing/desk-kit/session/useSignedInTrader";
import { lazy } from "react";
import { PricingParametersPanel } from "./chains/PricingParametersPanel";
import { DeskShell, type FullWidthViewOf } from "./shell/DeskShell";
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
const PricingSheetView = lazy(() =>
  import("./sheets/PricingSheetView").then((module) => ({ default: module.PricingSheetView })),
);
const RiskStrip = lazy(() => import("./quotes/RiskStrip").then((module) => ({ default: module.RiskStrip })));
const MarketsView = lazy(() =>
  import("@pricing/desk-kit/desk/MarketsView").then((module) => ({ default: module.MarketsView })),
);
const MarketNewsView = lazy(() =>
  import("./news/MarketNewsView").then((module) => ({ default: module.MarketNewsView })),
);
const NextEventBanner = lazy(() =>
  import("./news/NextEventBanner").then((module) => ({ default: module.NextEventBanner })),
);
const DeskParentOrders = lazy(() =>
  import("./quotes/DeskParentOrders").then((module) => ({ default: module.DeskParentOrders })),
);
const RequestAnalysis = lazy(() =>
  import("./analysis/RequestAnalysis").then((module) => ({ default: module.RequestAnalysis })),
);
const QuoteBlotter = lazy(() => import("./quotes/QuoteBlotter").then((module) => ({ default: module.QuoteBlotter })));

const cockpitViewOf: FullWidthViewOf = (view, board, underlyingSymbol, openChain) => {
  switch (view) {
    case "quoteRequests":
      return (
        <>
          <DeskParentOrders />
          <QuoteBlotter />
          <RequestAnalysis />
        </>
      );
    case "positions":
      return <DeskPositions board={board} />;
    case "sheets":
      return <PricingSheetView />;
    case "parameters":
      return <ParametersAndMarksView onOpenChain={openChain} />;
    case "news":
      return <MarketNewsView underlyingSymbol={underlyingSymbol} />;
    case "markets":
      return <MarketsView underlyingSymbol={underlyingSymbol} />;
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

function riskStripOf(user: SignedInTrader) {
  return canMakePrices(user) ? (
    <>
      <NextEventBanner />
      <RiskStrip />
    </>
  ) : null;
}

function pricingParametersOf(underlyingSymbol: string, expiryDate: string) {
  return <PricingParametersPanel underlyingSymbol={underlyingSymbol} expiryDate={expiryDate} />;
}

export function App() {
  return (
    <DeskShell
      availableViewsOf={viewsOf}
      firstViewOf={firstViewOf}
      fullWidthViewOf={cockpitViewOf}
      pricingParametersOf={pricingParametersOf}
      riskStripOf={riskStripOf}
    />
  );
}
