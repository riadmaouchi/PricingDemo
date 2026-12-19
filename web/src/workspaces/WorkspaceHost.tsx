import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { newWorkspaceId, useWorkspaces } from "./useWorkspaces";
import { WorkspaceView } from "./WorkspaceView";
import type { WidgetKind } from "./workspaces";

type WorkspaceHostProps = {
  besideTheChain: WidgetKind | null;
  offeredKinds: readonly WidgetKind[];
  renderWidget: (kind: WidgetKind) => ReactNode;
};

export function WorkspaceHost({ besideTheChain, offeredKinds, renderWidget }: Readonly<WorkspaceHostProps>) {
  const { t } = useTranslation();
  const { workspaces, change } = useWorkspaces(t("workspaces.firstName"), besideTheChain);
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
    />
  );
}
