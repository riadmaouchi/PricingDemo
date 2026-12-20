import { useCallback, useEffect, useRef, useState } from "react";
import { readFromGateway, replaceOnGateway } from "../gateway/gatewayRequests";
import {
  deskPreferenceChannel,
  type PreferenceChannel,
  usePreferenceFromOtherTabs,
} from "../realtime/preferenceChannel";
import { firstWorkspaces, type UserWorkspaces, userWorkspacesOf, type WidgetKind } from "./workspaces";

export const workspacesPath = "/bff/workspaces";

export type WorkspaceStore = {
  read: () => Promise<UserWorkspaces | null>;
  save: (workspaces: UserWorkspaces) => Promise<void>;
};

export const gatewayWorkspaceStore: WorkspaceStore = {
  read: async () => userWorkspacesOf(await readFromGateway<unknown>(workspacesPath)),
  save: (workspaces) => replaceOnGateway(workspacesPath, workspaces),
};

export const workspacesPreference = "workspaces";

export const newWorkspaceId = () => `w-${crypto.randomUUID().slice(0, 8)}`;

export function useWorkspaces(
  firstName: string,
  besideTheChain: WidgetKind | null,
  store: WorkspaceStore = gatewayWorkspaceStore,
  idOf: () => string = newWorkspaceId,
  channel: PreferenceChannel = deskPreferenceChannel,
  firstWorkspacesOf?: (idOf: () => string) => UserWorkspaces,
) {
  const [workspaces, setWorkspaces] = useState<UserWorkspaces | null>(null);
  const firstOf = useRef(() =>
    firstWorkspacesOf ? firstWorkspacesOf(idOf) : firstWorkspaces(firstName, besideTheChain, idOf),
  );
  useEffect(() => {
    let isCurrent = true;
    const settle = (saved: UserWorkspaces | null) => {
      if (!isCurrent) {
        return;
      }
      if (saved !== null) {
        setWorkspaces(saved);
        return;
      }
      const first = firstOf.current();
      setWorkspaces(first);
      store.save(first).catch(() => {});
    };
    store.read().then(settle, () => settle(null));
    return () => {
      isCurrent = false;
    };
  }, [store]);
  const change = useCallback(
    (next: (current: UserWorkspaces) => UserWorkspaces) =>
      setWorkspaces((current) => {
        if (current === null) {
          return current;
        }
        const changed = next(current);
        if (changed !== current) {
          store.save(changed).catch(() => {});
          channel.announce(workspacesPreference, changed);
        }
        return changed;
      }),
    [store, channel],
  );
  usePreferenceFromOtherTabs(workspacesPreference, userWorkspacesOf, setWorkspaces, channel);
  return { workspaces, change };
}
