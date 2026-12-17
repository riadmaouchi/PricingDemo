import { MarketsView } from "../desk/MarketsView";
import { InstrumentsBrowser } from "../instruments/InstrumentsBrowser";
import { DeskShell, type FullWidthViewOf } from "../shell/DeskShell";
import type { DeskView } from "../shell/TopBar";

export const clientViews: readonly DeskView[] = ["chain", "markets", "instruments"];

const clientViewOf: FullWidthViewOf = (view, _board, underlyingSymbol) =>
  view === "markets" ? <MarketsView underlyingSymbol={underlyingSymbol} /> : <InstrumentsBrowser />;

export function ClientApp() {
  return <DeskShell availableViewsOf={() => clientViews} fullWidthViewOf={clientViewOf} />;
}
