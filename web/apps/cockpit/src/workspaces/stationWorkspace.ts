import { deskPreferenceChannel, type PreferenceChannel } from "@pricing/desk-kit/realtime/preferenceChannel";
import {
  gatewayWorkspaceStore,
  newWorkspaceId,
  type WorkspaceStore,
  workspacesPreference,
} from "@pricing/desk-kit/workspaces/useWorkspaces";
import {
  createWorkspace,
  mostWorkspaces,
  type UserWorkspaces,
  type WorkspaceWidget,
} from "@pricing/desk-kit/workspaces/workspaces";

type Block = Omit<WorkspaceWidget, "id">;

const stationBlocks: readonly Block[] = [
  { kind: "openRequests", x: 0, y: 0, width: 2, height: 20 },
  { kind: "chain", x: 2, y: 0, width: 7, height: 14 },
  { kind: "underlyingPositions", x: 2, y: 14, width: 4, height: 6 },
  { kind: "hedges", x: 6, y: 14, width: 3, height: 6 },
  { kind: "ticket", x: 9, y: 0, width: 3, height: 20 },
];

const quotingBlocks: readonly Block[] = [
  { kind: "openRequests", x: 0, y: 0, width: 2, height: 20 },
  { kind: "chain", x: 2, y: 0, width: 7, height: 12 },
  { kind: "sheets", x: 2, y: 12, width: 7, height: 8 },
  { kind: "ticket", x: 9, y: 0, width: 3, height: 20 },
];

const volatilityBlocks: readonly Block[] = [
  { kind: "chain", x: 0, y: 0, width: 7, height: 20, group: "blue" },
  { kind: "smile", x: 7, y: 0, width: 5, height: 10, group: "blue" },
  { kind: "smile", x: 7, y: 10, width: 5, height: 10, group: "orange" },
];

const riskBlocks: readonly Block[] = [
  { kind: "risk", x: 0, y: 0, width: 3, height: 10 },
  { kind: "greeks", x: 3, y: 0, width: 9, height: 10 },
  { kind: "alerts", x: 0, y: 10, width: 3, height: 10 },
  { kind: "result", x: 3, y: 10, width: 5, height: 10 },
  { kind: "hedges", x: 8, y: 10, width: 4, height: 10 },
];

const expiryBlocks: readonly Block[] = [
  { kind: "chain", x: 0, y: 0, width: 7, height: 12 },
  { kind: "nearExpiries", x: 7, y: 0, width: 5, height: 12 },
  { kind: "underlyingPositions", x: 0, y: 12, width: 7, height: 8 },
  { kind: "hedges", x: 7, y: 12, width: 5, height: 8 },
];

const identified = (blocks: readonly Block[], idOf: () => string): WorkspaceWidget[] =>
  blocks.map((block) => ({ id: idOf(), ...block }));

export const readyMadeWorkspaces = [
  { model: "quoting", widgetsOf: (idOf: () => string) => identified(quotingBlocks, idOf) },
  { model: "volatility", widgetsOf: (idOf: () => string) => identified(volatilityBlocks, idOf) },
  { model: "risk", widgetsOf: (idOf: () => string) => identified(riskBlocks, idOf) },
  { model: "expiry", widgetsOf: (idOf: () => string) => identified(expiryBlocks, idOf) },
] as const;

export const stationWidgetsOf = (idOf: () => string): WorkspaceWidget[] => identified(stationBlocks, idOf);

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
