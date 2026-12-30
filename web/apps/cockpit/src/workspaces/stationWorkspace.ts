import { deskPreferenceChannel, type PreferenceChannel } from "@pricing/desk-kit/realtime/preferenceChannel";
import {
  gatewayWorkspaceStore,
  newWorkspaceId,
  type WorkspaceStore,
  workspacesPreference,
} from "@pricing/desk-kit/workspaces/useWorkspaces";
import type { WidgetKind } from "@pricing/desk-kit/workspaces/widgetKinds";
import {
  createWorkspace,
  mostWorkspaces,
  type UserWorkspaces,
  type WorkspaceWidget,
} from "@pricing/desk-kit/workspaces/workspaces";

const stationBlocks = [
  { kind: "openRequests", x: 0, y: 0, width: 2, height: 20 },
  { kind: "chain", x: 2, y: 0, width: 7, height: 14 },
  { kind: "underlyingPositions", x: 2, y: 14, width: 4, height: 6 },
  { kind: "hedges", x: 6, y: 14, width: 3, height: 6 },
  { kind: "ticket", x: 9, y: 0, width: 3, height: 20 },
] as const satisfies readonly (Omit<WorkspaceWidget, "id"> & { kind: WidgetKind })[];

export const stationWidgetsOf = (idOf: () => string): WorkspaceWidget[] =>
  stationBlocks.map((block) => ({ id: idOf(), ...block }));

export function workspacesFromTheStation(name: string, idOf: () => string): UserWorkspaces {
  const id = idOf();
  return { activeWorkspaceId: id, workspaces: [{ id, name, widgets: stationWidgetsOf(idOf) }] };
}

export type StationCopy = "copied" | "tooMany";

export async function copyTheStation(
  name: string,
  store: WorkspaceStore = gatewayWorkspaceStore,
  channel: PreferenceChannel = deskPreferenceChannel,
  idOf: () => string = newWorkspaceId,
): Promise<StationCopy> {
  const saved = await store.read();
  if (saved !== null && saved.workspaces.length >= mostWorkspaces) {
    return "tooMany";
  }
  const withTheCopy =
    saved === null
      ? workspacesFromTheStation(name, idOf)
      : createWorkspace(saved, name, idOf(), stationWidgetsOf(idOf));
  await store.save(withTheCopy);
  channel.announce(workspacesPreference, withTheCopy);
  return "copied";
}
