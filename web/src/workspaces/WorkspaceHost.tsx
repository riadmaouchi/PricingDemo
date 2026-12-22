import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { deskPreferenceChannel } from "../realtime/preferenceChannel";
import { gatewayWorkspaceStore, newWorkspaceId, useWorkspaces } from "./useWorkspaces";
import { WorkspaceView } from "./WorkspaceView";
import { firstWorkspaces, type UserWorkspaces, type WidgetKind } from "./workspaces";

type WorkspaceHostProps = {
  offeredKinds: readonly WidgetKind[];
  renderWidget: (kind: WidgetKind) => ReactNode;
  firstWorkspacesOf?: (idOf: () => string) => UserWorkspaces;
};

export function WorkspaceHost({ offeredKinds, renderWidget, firstWorkspacesOf }: Readonly<WorkspaceHostProps>) {
  const { t } = useTranslation();
  const { workspaces, change } = useWorkspaces(
    t("workspaces.firstName"),
    gatewayWorkspaceStore,
    newWorkspaceId,
    deskPreferenceChannel,
    firstWorkspacesOf,
  );
  if (workspaces === null) {
    return <div className="grid-skeleton" />;
  }
  return (
    <WorkspaceView
      workspaces={workspaces}
      offeredKinds={offeredKinds}
      onChange={change}
      renderWidget={renderWidget}
      newId={newWorkspaceId}
      defaultsOf={() =>
        firstWorkspacesOf
          ? firstWorkspacesOf(newWorkspaceId)
          : firstWorkspaces(t("workspaces.firstName"), newWorkspaceId)
      }
    />
  );
}
