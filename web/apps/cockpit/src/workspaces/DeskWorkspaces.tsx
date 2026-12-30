import type { ChainFocus } from "@pricing/desk-kit/chains/chainFocus";
import { SavedWorkspacesView, useSavedWorkspaces } from "@pricing/desk-kit/workspaces/WorkspaceHost";
import type { WidgetKind } from "@pricing/desk-kit/workspaces/widgetKinds";
import {
  activeWorkspaceOf,
  type UserWorkspaces,
  type Workspace,
  type WorkspaceWidget,
} from "@pricing/desk-kit/workspaces/workspaces";
import { type ReactNode, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { PersonalAlertsPanel } from "../alerts/PersonalAlerts";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { BookGreeks, deltaLimitOf } from "../positions/BookGreeks";
import { BookResult } from "../positions/BookResult";
import { NearExpiries } from "../positions/NearExpiries";
import { RequestsView } from "../quotes/RequestsView";
import { FullSheetView } from "../sheets/FullSheetView";
import { PricingSheetView } from "../sheets/PricingSheetView";
import type { ShownChain, WorkspaceMarket } from "../shell/DeskShell";
import { WindowButton } from "../shell/PanelWindowOpener";
import { widgetTitleOf } from "../shell/panelTitle";
import { panelWindowAt } from "../shell/panelWindows";
import { StationRequests } from "../station/StationRequests";
import { StationTicket } from "../station/StationTicket";
import { UnderlyingHedges } from "../station/UnderlyingHedges";
import { UnderlyingPositions } from "../station/UnderlyingPositions";
import { useStation } from "../station/useStation";
import { DeskRiskWidget } from "./DeskRiskWidget";
import { LinkedWidget, WidgetGroupChoice } from "./LinkedWidget";
import { canBeLinked, chainOfGroup, groupOf, linkWidget, showInGroup } from "./linkedWidgets";
import { SmileWidget } from "./SmileWidget";
import { readyMadeWorkspaces, stationWidgetsOf, workspacesFromTheStation } from "./stationWorkspace";
import type { WidgetGroup } from "./widgetGroups";
import { opensInAWindow, type WidgetInAWindow, widgetPathOf } from "./widgetWindow";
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
  "nearExpiries",
  "result",
  "hedges",
  "risk",
  "alerts",
  "quoteRequests",
  "positions",
  "markets",
];

function workspaceShownBy(all: UserWorkspaces, shownAlone: WidgetInAWindow | null): Workspace | null {
  return shownAlone === null
    ? activeWorkspaceOf(all)
    : (all.workspaces.find((workspace) => workspace.id === shownAlone.workspaceId) ?? null);
}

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
  widget: shownAlone,
  onHedgesShown,
  isBelowTheRiskStrip,
  otherWidgetOf,
}: Readonly<DeskWorkspacesProps>) {
  const { t } = useTranslation();
  const saved = useSavedWorkspaces((idOf) => workspacesFromTheStation(t("workspaces.firstName"), idOf));
  const workspace = saved.workspaces === null ? null : workspaceShownBy(saved.workspaces, shownAlone);
  const widgets = shownAlone === null ? (workspace?.widgets ?? []) : [shownAlone];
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
      case "nearExpiries":
        return <NearExpiries underlyingSymbol={shownSymbol} />;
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
  const contentOf = (kind: WidgetKind, group: WidgetGroup | null): ReactNode => {
    if (group === null) {
      return blockOf(kind, null);
    }
    if (workspace === null) {
      return saved.workspaces === null ? <div className="grid-skeleton" /> : <p>{t("workspaceGroups.deleted")}</p>;
    }
    const chain = chainOfGroup(workspace, group) ?? deskChain;
    return (
      <LinkedWidget
        group={group}
        chain={chain}
        onChain={(next) => saved.change((all) => showInGroup(all, workspace.id, group, next))}
      >
        {(shown) => blockOf(kind, { ...shown, underlyingSymbol: chain.underlyingSymbol })}
      </LinkedWidget>
    );
  };
  const controlsOf = (widget: WorkspaceWidget): ReactNode => {
    const name = t(`workspaces.widgets.${widget.kind}`);
    const group = groupOf(widget);
    return (
      <>
        {canBeLinked(widget.kind) && (
          <WidgetGroupChoice
            widget={name}
            group={group}
            onGroup={(chosen) => saved.change((all) => linkWidget(all, widget.id, chosen, deskChain))}
          />
        )}
        {workspace !== null && opensInAWindow(widget.kind) && (
          <WindowButton
            size="icon-xs"
            label={t("panelWindow.open", { view: name })}
            panelOf={() =>
              panelWindowAt(
                widgetPathOf({ workspaceId: workspace.id, kind: widget.kind, group }, deskChain),
                widgetTitleOf(t, widget.kind),
              )
            }
          />
        )}
      </>
    );
  };
  if (shownAlone !== null) {
    return (
      <section
        className={`desk-widget desk-widget--${shownAlone.kind}`}
        aria-label={t(`workspaces.widgets.${shownAlone.kind}`)}
      >
        {contentOf(shownAlone.kind, shownAlone.group)}
      </section>
    );
  }
  return (
    <SavedWorkspacesView
      saved={saved}
      offeredKinds={offeredKinds}
      models={[
        ...readyMadeWorkspaces.map(({ model, widgetsOf }) => ({ name: t(`workspaceModels.${model}`), widgetsOf })),
        { name: t("station.copyName"), widgetsOf: stationWidgetsOf },
      ]}
      renderWidget={(kind, widget) => (
        <div className={`desk-widget desk-widget--${kind}`}>{contentOf(kind, groupOf(widget))}</div>
      )}
      controlOf={controlsOf}
    />
  );
}
