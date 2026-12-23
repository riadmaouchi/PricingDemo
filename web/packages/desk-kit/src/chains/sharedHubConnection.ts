import type { HubConnection, HubConnectionState } from "@microsoft/signalr";

type Listener = () => void;
type StopListening = () => void;

export type DeskHubConnection = Pick<HubConnection, "invoke" | "stream">;

export type SharedHubConnection = {
  connected: () => Promise<DeskHubConnection>;
  onReconnecting: (listener: Listener) => StopListening;
  onReconnected: (listener: Listener) => StopListening;
  onClosed: (listener: Listener) => StopListening;
};

function listenersOf() {
  const listeners = new Set<Listener>();
  return {
    add(listener: Listener): StopListening {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    notify() {
      for (const listener of [...listeners]) {
        listener();
      }
    },
  };
}

const disconnected: `${HubConnectionState.Disconnected}` = "Disconnected";

export function sharedHubConnection(build: () => HubConnection | Promise<HubConnection>): SharedHubConnection {
  let connection: Promise<HubConnection> | null = null;
  let started: Promise<HubConnection> | null = null;
  const reconnecting = listenersOf();
  const reconnected = listenersOf();
  const closed = listenersOf();

  const listenedTo = (hub: HubConnection): HubConnection => {
    hub.onreconnecting(reconnecting.notify);
    hub.onreconnected(reconnected.notify);
    hub.onclose(() => {
      started = null;
      closed.notify();
    });
    globalThis.addEventListener?.("pagehide", () => {
      void hub.stop();
    });
    return hub;
  };

  const built = (): Promise<HubConnection> => {
    connection ??= Promise.resolve(build()).then(listenedTo);
    return connection;
  };

  const opened = (hub: HubConnection): Promise<HubConnection> => {
    if (started === null || hub.state === disconnected) {
      const opening = hub.start().then(() => hub);
      started = opening;
      opening.catch(() => {
        if (started === opening) {
          started = null;
        }
      });
    }
    return started;
  };

  return {
    connected: () => built().then(opened),
    onReconnecting: reconnecting.add,
    onReconnected: reconnected.add,
    onClosed: closed.add,
  };
}
