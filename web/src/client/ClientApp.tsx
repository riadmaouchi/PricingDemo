import { lazy } from "react";
import { MarketsView } from "../desk/MarketsView";
import { InstrumentsBrowser } from "../instruments/InstrumentsBrowser";
import { DeskShell, type FullWidthViewOf } from "../shell/DeskShell";
import type { DeskView } from "../shell/TopBar";

const OwnTrades = lazy(() => import("./OwnTrades").then((module) => ({ default: module.OwnTrades })));

export const clientViews: readonly DeskView[] = ["chain", "trades", "markets", "instruments"];

const clientViewOf: FullWidthViewOf = (view, _board, underlyingSymbol) => {
  if (view === "trades") {
    return <OwnTrades />;
  }
  return view === "markets" ? <MarketsView underlyingSymbol={underlyingSymbol} /> : <InstrumentsBrowser />;
};

export function ClientApp() {
  return <DeskShell availableViewsOf={() => clientViews} fullWidthViewOf={clientViewOf} />;
}
