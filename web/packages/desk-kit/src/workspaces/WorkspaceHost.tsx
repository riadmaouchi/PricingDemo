import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { deskPreferenceChannel } from "../realtime/preferenceChannel";
import { gatewayWorkspaceStore, newWorkspaceId, useWorkspaces } from "./useWorkspaces";
import { type WorkspaceModel, WorkspaceView } from "./WorkspaceView";
import type { WidgetKind } from "./widgetKinds";
import { firstWorkspaces, type UserWorkspaces, type WorkspaceWidget } from "./workspaces";

type FirstWorkspacesOf = (idOf: () => string) => UserWorkspaces;

export type SavedWorkspaces = ReturnType<typeof useSavedWorkspaces>;

export function useSavedWorkspaces(firstWorkspacesOf?: FirstWorkspacesOf) {
  const { t } = useTranslation();
  const startingOf = firstWorkspacesOf ?? ((idOf: () => string) => firstWorkspaces(t("workspaces.firstName"), idOf));
  const { workspaces, change } = useWorkspaces(
    t("workspaces.firstName"),
    gatewayWorkspaceStore,
    newWorkspaceId,
    deskPreferenceChannel,
    startingOf,
  );
  return { workspaces, change, startingWorkspaces: () => startingOf(newWorkspaceId) };
}

type WidgetsShown = {
  offeredKinds: readonly WidgetKind[];
  renderWidget: (kind: WidgetKind, widget: WorkspaceWidget) => ReactNode;
  controlOf?: (widget: WorkspaceWidget) => ReactNode;
  models?: readonly WorkspaceModel[];
};

export function SavedWorkspacesView({
  saved: { workspaces, change, startingWorkspaces },
  offeredKinds,
  renderWidget,
  controlOf,
  models,
}: Readonly<WidgetsShown & { saved: SavedWorkspaces }>) {
  if (workspaces === null) {
    return <div className="grid-skeleton" />;
  }
  return (
    <WorkspaceView
      workspaces={workspaces}
      offeredKinds={offeredKinds}
      onChange={change}
      renderWidget={renderWidget}
      controlOf={controlOf}
      newId={newWorkspaceId}
      defaultsOf={startingWorkspaces}
      models={models}
    />
  );
}

export function WorkspaceHost({
  firstWorkspacesOf,
  ...shown
}: Readonly<WidgetsShown & { firstWorkspacesOf?: FirstWorkspacesOf }>) {
  return <SavedWorkspacesView saved={useSavedWorkspaces(firstWorkspacesOf)} {...shown} />;
}
