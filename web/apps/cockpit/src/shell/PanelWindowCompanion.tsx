import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { addWorkspaceMessages } from "@pricing/desk-kit/workspaces/workspaceMessages";
import { useCallback, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { useLocation } from "wouter";
import { deskLocationOf } from "./deskPaths";
import { panelTitleOf, widgetTitleOf } from "./panelTitle";
import { useTraderPresence } from "./traderPresence";

addWorkspaceMessages();

function TraderPresence() {
  const client = useDeskQuoteRequests();
  const reportPresence = useCallback(() => client.reportPresence(), [client]);
  useTraderPresence(reportPresence);
  return null;
}

export function PanelWindowCompanion({ reportsPresence }: Readonly<{ reportsPresence: boolean }>) {
  const { t } = useTranslation();
  const [pathname] = useLocation();
  const { view, selection, widget } = deskLocationOf(pathname);
  const titleOfTheView = view === null ? null : panelTitleOf(t, view, selection);
  const title = widget ? widgetTitleOf(t, widget.kind) : titleOfTheView;
  useEffect(() => {
    if (title !== null) {
      document.title = title;
    }
  }, [title]);
  return reportsPresence ? <TraderPresence /> : null;
}
