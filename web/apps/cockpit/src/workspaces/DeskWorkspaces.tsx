import type { ChainFocus } from "@pricing/desk-kit/chains/chainFocus";
import { SavedWorkspacesView, useSavedWorkspaces } from "@pricing/desk-kit/workspaces/WorkspaceHost";
import { activeWorkspaceOf, type WidgetKind, type WorkspaceWidget } from "@pricing/desk-kit/workspaces/workspaces";
import { type ReactNode, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { PersonalAlertsPanel } from "../alerts/PersonalAlerts";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { BookGreeks, deltaLimitOf } from "../positions/BookGreeks";
import { BookResult } from "../positions/BookResult";
import { RequestsView } from "../quotes/RequestsView";
import { FullSheetView } from "../sheets/FullSheetView";
import { PricingSheetView } from "../sheets/PricingSheetView";
import type { ShownChain, WorkspaceMarket } from "../shell/DeskShell";
import { StationRequests } from "../station/StationRequests";
import { StationTicket } from "../station/StationTicket";
import { UnderlyingHedges } from "../station/UnderlyingHedges";
import { UnderlyingPositions } from "../station/UnderlyingPositions";
import { useStation } from "../station/useStation";
import { DeskRiskWidget } from "./DeskRiskWidget";
import { LinkedWidget, WidgetGroupChoice } from "./LinkedWidget";
import { canBeLinked, chainOfGroup, groupOf, linkWidget, showInGroup } from "./linkedWidgets";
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

type LinkedChain = ShownChain & { underlyingSymbol: string };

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
  const deskChain = { underlyingSymbol, expiryDate: board?.ExpiryDate ?? "" };
  const focusOn = (shown: ShownChain | null): ChainFocus | null =>
    hasATicket
      ? {
          ...station.focus,
          onChooseOption: (option) => {
            if (shown !== null) {
              followChain({ underlyingSymbol: option.underlyingSymbol, expiryDate: option.expiryDate });
            }
            station.calculateOn(option);
          },
        }
      : null;
  const blockOf = (kind: WidgetKind, linked: LinkedChain | null): ReactNode => {
    const shownBoard = linked === null ? board : linked.board;
    const shownSymbol = linked?.underlyingSymbol ?? underlyingSymbol;
    switch (kind) {
      case "chain":
        return linked === null ? chainOf(focusOn(null)) : chainOf(focusOn(linked), linked);
      case "smile":
        return <SmileWidget board={shownBoard} theme={theme} />;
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
            underlyingSymbol={shownSymbol}
            board={shownBoard}
            chosenOptionIds={hasATicket ? station.chosenOptionIds : []}
          />
        );
      case "greeks":
        return <BookGreeks underlyingSymbol={shownSymbol} deltaLimit={deltaLimitOf(inbox.desk)} />;
      case "result":
        return <BookResult underlyingSymbol={shownSymbol} />;
      case "hedges":
        return (
          inbox.desk && (
            <UnderlyingHedges
              underlyingSymbol={shownSymbol}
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
  const contentOf = (widget: WorkspaceWidget): ReactNode => {
    const group = groupOf(widget);
    if (group === null || saved.workspaces === null) {
      return blockOf(widget.kind, null);
    }
    const chain = chainOfGroup(activeWorkspaceOf(saved.workspaces), group) ?? deskChain;
    return (
      <LinkedWidget
        group={group}
        chain={chain}
        onChain={(next) => saved.change((all) => showInGroup(all, group, next))}
      >
        {(shown) => blockOf(widget.kind, { ...shown, underlyingSymbol: chain.underlyingSymbol })}
      </LinkedWidget>
    );
  };
  const groupChoiceOf = (widget: WorkspaceWidget): ReactNode =>
    canBeLinked(widget.kind) && (
      <WidgetGroupChoice
        widget={t(`workspaces.widgets.${widget.kind}`)}
        group={groupOf(widget)}
        onGroup={(group) => saved.change((all) => linkWidget(all, widget.id, group, deskChain))}
      />
    );
  return (
    <SavedWorkspacesView
      saved={saved}
      offeredKinds={offeredKinds}
      models={[{ name: t("station.copyName"), widgetsOf: stationWidgetsOf }]}
      renderWidget={(kind, widget) => <div className={`desk-widget desk-widget--${kind}`}>{contentOf(widget)}</div>}
      controlOf={groupChoiceOf}
    />
  );
}
