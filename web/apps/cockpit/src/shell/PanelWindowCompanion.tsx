import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useCallback, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { useLocation } from "wouter";
import { deskLocationOf } from "./deskPaths";
import { panelTitleOf } from "./panelTitle";
import { useTraderPresence } from "./traderPresence";

function TraderPresence() {
  const client = useDeskQuoteRequests();
  const reportPresence = useCallback(() => client.reportPresence(), [client]);
  useTraderPresence(reportPresence);
  return null;
}

export function PanelWindowCompanion({ reportsPresence }: Readonly<{ reportsPresence: boolean }>) {
  const { t } = useTranslation();
  const [pathname] = useLocation();
  const { view, selection } = deskLocationOf(pathname);
  const title = view === null ? null : panelTitleOf(t, view, selection);
  useEffect(() => {
    if (title !== null) {
      document.title = title;
    }
  }, [title]);
  return reportsPresence ? <TraderPresence /> : null;
}
