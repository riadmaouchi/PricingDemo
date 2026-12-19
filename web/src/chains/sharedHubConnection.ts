import { type HubConnection, HubConnectionState } from "@microsoft/signalr";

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

export function sharedHubConnection(build: () => HubConnection): SharedHubConnection {
  let connection: HubConnection | null = null;
  let started: Promise<HubConnection> | null = null;
  const reconnecting = listenersOf();
  const reconnected = listenersOf();
  const closed = listenersOf();

  const built = (): HubConnection => {
    if (connection === null) {
      connection = build();
      connection.onreconnecting(reconnecting.notify);
      connection.onreconnected(reconnected.notify);
      connection.onclose(() => {
        started = null;
        closed.notify();
      });
      const leaving = connection;
      globalThis.addEventListener?.("pagehide", () => {
        void leaving.stop();
      });
    }
    return connection;
  };

  return {
    connected: () => {
      const hub = built();
      if (started === null || hub.state === HubConnectionState.Disconnected) {
        const opening = hub.start().then(() => hub);
        started = opening;
        opening.catch(() => {
          if (started === opening) {
            started = null;
          }
        });
      }
      return started;
    },
    onReconnecting: reconnecting.add,
    onReconnected: reconnected.add,
    onClosed: closed.add,
  };
}
