import { SavedWorkspacesView, useSavedWorkspaces } from "@pricing/desk-kit/workspaces/WorkspaceHost";
import { activeWorkspaceOf, type WidgetKind } from "@pricing/desk-kit/workspaces/workspaces";
import { type ReactNode, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { PersonalAlertsPanel } from "../alerts/PersonalAlerts";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { BookGreeks, deltaLimitOf } from "../positions/BookGreeks";
import { BookResult } from "../positions/BookResult";
import { RequestsView } from "../quotes/RequestsView";
import { FullSheetView } from "../sheets/FullSheetView";
import { PricingSheetView } from "../sheets/PricingSheetView";
import type { WorkspaceMarket } from "../shell/DeskShell";
import { StationRequests } from "../station/StationRequests";
import { StationTicket } from "../station/StationTicket";
import { UnderlyingHedges } from "../station/UnderlyingHedges";
import { UnderlyingPositions } from "../station/UnderlyingPositions";
import { useStation } from "../station/useStation";
import { DeskRiskWidget } from "./DeskRiskWidget";
import { SmileWidget } from "./SmileWidget";
import { stationWidgetsOf, workspacesFromTheStation } from "./stationWorkspace";
import "./DeskWorkspaces.css";

addCockpitViewMessages();

const offeredKinds: readonly WidgetKind[] = [
  "openRequests",
  "ticket",
  "chain",
  "smile",
  "sheets",
  "underlyingPositions",
  "greeks",
  "result",
  "hedges",
  "risk",
  "alerts",
  "quoteRequests",
  "positions",
  "markets",
];

type DeskWorkspacesProps = WorkspaceMarket & {
  isBelowTheRiskStrip: boolean;
  otherWidgetOf: (kind: "positions" | "markets") => ReactNode;
};

export function DeskWorkspaces({
  chainOf,
  board,
  underlyingSymbol,
  followChain,
  theme,
  onHedgesShown,
  isBelowTheRiskStrip,
  otherWidgetOf,
}: Readonly<DeskWorkspacesProps>) {
  const { t } = useTranslation();
  const saved = useSavedWorkspaces((idOf) => workspacesFromTheStation(t("workspaces.firstName"), idOf));
  const widgets = saved.workspaces === null ? [] : activeWorkspaceOf(saved.workspaces).widgets;
  const shows = (kind: WidgetKind) => widgets.some((widget) => widget.kind === kind);
  const hasATicket = shows("ticket");
  const hasHedges = shows("hedges");
  const chainFollowsTheRequest = hasATicket || shows("openRequests");
  const station = useStation({
    board,
    followChain,
    chainFollowsTheRequest,
    listensToKeys: chainFollowsTheRequest || hasHedges || shows("quoteRequests"),
  });
  const { inbox } = station;
  useEffect(() => {
    onHedgesShown(hasHedges);
    return () => onHedgesShown(false);
  }, [hasHedges, onHedgesShown]);
  const blockOf = (kind: WidgetKind): ReactNode => {
    switch (kind) {
      case "chain":
        return chainOf(hasATicket ? station.focus : null);
      case "smile":
        return <SmileWidget board={board} theme={theme} />;
      case "openRequests":
        return <StationRequests inbox={inbox} shownRequestId={station.shownRequest?.RequestId ?? null} />;
      case "ticket":
        return <StationTicket station={station} board={board} hasASheet={shows("sheets")} />;
      case "sheets":
        return hasATicket ? (
          <PricingSheetView
            isUnderTheChain
            rowsToAdd={station.rowsToAdd}
            onAdded={station.rowsAreAdded}
            onCalculate={station.calculatePackage}
          />
        ) : (
          <FullSheetView />
        );
      case "underlyingPositions":
        return (
          <UnderlyingPositions
            underlyingSymbol={underlyingSymbol}
            board={board}
            chosenOptionIds={hasATicket ? station.chosenOptionIds : []}
          />
        );
      case "greeks":
        return <BookGreeks underlyingSymbol={underlyingSymbol} deltaLimit={deltaLimitOf(inbox.desk)} />;
      case "result":
        return <BookResult underlyingSymbol={underlyingSymbol} />;
      case "hedges":
        return (
          inbox.desk && (
            <UnderlyingHedges
              underlyingSymbol={underlyingSymbol}
              desk={inbox.desk}
              onHedged={() => void inbox.refreshDesk()}
              hedgeCalls={inbox.hedgeCalls}
            />
          )
        );
      case "risk":
        return inbox.desk && <DeskRiskWidget desk={inbox.desk} />;
      case "alerts":
        return <PersonalAlertsPanel />;
      case "quoteRequests":
        return <RequestsView isBelowTheRiskStrip={isBelowTheRiskStrip} inbox={inbox} showsTheRequest={!hasATicket} />;
      case "positions":
      case "markets":
        return otherWidgetOf(kind);
      default:
        return null;
    }
  };
  return (
    <SavedWorkspacesView
      saved={saved}
      offeredKinds={offeredKinds}
      models={[{ name: t("station.copyName"), widgetsOf: stationWidgetsOf }]}
      renderWidget={(kind) => <div className={`desk-widget desk-widget--${kind}`}>{blockOf(kind)}</div>}
    />
  );
}
