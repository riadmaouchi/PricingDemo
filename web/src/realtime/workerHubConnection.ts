import type { IStreamSubscriber } from "@microsoft/signalr";
import type { DeskHubConnection, SharedHubConnection } from "../chains/sharedHubConnection";
import type { TabRequest, WorkerMessage } from "./hubMessages";

export type WorkerPort = {
  postMessage: (request: TabRequest) => void;
  addEventListener: (type: "message", listener: (event: { data: WorkerMessage }) => void) => void;
};

type Listener = () => void;

export function workerHubConnection(
  port: WorkerPort,
  hub: string,
  nextId: () => string = () => crypto.randomUUID(),
): SharedHubConnection {
  const answers = new Map<string, { resolve: (value: unknown) => void; reject: (error: Error) => void }>();
  const streams = new Map<string, IStreamSubscriber<unknown>>();
  const listeners = {
    reconnecting: new Set<Listener>(),
    reconnected: new Set<Listener>(),
    closed: new Set<Listener>(),
  };
  port.addEventListener("message", ({ data }) => {
    if (data.kind === "ready") {
      return;
    }
    if (data.kind === "connection") {
      if (data.hub === hub) {
        for (const listener of [...listeners[data.state]]) {
          listener();
        }
      }
      return;
    }
    const answer = answers.get(data.id);
    if (answer) {
      answers.delete(data.id);
      if (data.kind === "result") {
        answer.resolve(data.value);
      } else if (data.kind === "failure") {
        answer.reject(new Error(data.message));
      }
      return;
    }
    const subscriber = streams.get(data.id);
    if (!subscriber) {
      return;
    }
    if (data.kind === "item") {
      subscriber.next(data.value);
    } else if (data.kind === "complete") {
      streams.delete(data.id);
      subscriber.complete();
    } else if (data.kind === "failure") {
      streams.delete(data.id);
      subscriber.error(new Error(data.message));
    }
  });
  const connection: DeskHubConnection = {
    invoke: <T>(method: string, ...args: unknown[]) =>
      new Promise<T>((resolve, reject) => {
        const id = nextId();
        answers.set(id, { resolve: (value) => resolve(value as T), reject });
        port.postMessage({ kind: "invoke", id, hub, method, args });
      }),
    stream: <T>(method: string, ...args: unknown[]) => ({
      subscribe: (subscriber: IStreamSubscriber<T>) => {
        const id = nextId();
        streams.set(id, subscriber as IStreamSubscriber<unknown>);
        port.postMessage({ kind: "stream", id, hub, method, args });
        return {
          dispose: () => {
            if (streams.delete(id)) {
              port.postMessage({ kind: "cancel", id });
            }
          },
        };
      },
    }),
  };
  const listen = (set: Set<Listener>) => (listener: Listener) => {
    set.add(listener);
    return () => set.delete(listener);
  };
  return {
    connected: () => Promise.resolve(connection),
    onReconnecting: listen(listeners.reconnecting),
    onReconnected: listen(listeners.reconnected),
    onClosed: listen(listeners.closed),
  };
}
