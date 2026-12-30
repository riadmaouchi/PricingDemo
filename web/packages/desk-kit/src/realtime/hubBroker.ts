import type { ConnectionState, TabRequest, WorkerMessage } from "./hubMessages";
import { SharedStreams, type StreamKey, streamKeyOf } from "./sharedStreams";

export type BrokeredHub = {
  invoke(method: string, ...args: unknown[]): Promise<unknown>;
  stream(
    method: string,
    ...args: unknown[]
  ): {
    subscribe(subscriber: { next: (value: unknown) => void; error: (error: unknown) => void; complete: () => void }): {
      dispose(): void;
    };
  };
};

export type Tab = { post: (message: WorkerMessage) => void };

const messageOf = (error: unknown) => (error instanceof Error ? error.message : String(error));

export function createHubBroker(connected: (hub: string) => Promise<BrokeredHub>) {
  const tabs = new Set<Tab>();
  const streams = new SharedStreams<Tab>();
  const openStreams = new Map<StreamKey, { dispose(): void }>();

  const tell = (key: StreamKey, message: (subscription: string) => WorkerMessage) => {
    for (const watcher of streams.watchersOf(key)) {
      watcher.tab.post(message(watcher.subscription));
    }
  };

  const ended = (key: StreamKey, message: (subscription: string) => WorkerMessage) => {
    openStreams.delete(key);
    for (const watcher of streams.end(key)) {
      watcher.tab.post(message(watcher.subscription));
    }
  };

  const close = (key: StreamKey | undefined) => {
    if (key !== undefined) {
      openStreams.get(key)?.dispose();
      openStreams.delete(key);
    }
  };

  const open = (key: StreamKey, hub: string, method: string, args: unknown[]) => {
    connected(hub)
      .then((connection) => {
        if (streams.watchersOf(key).length === 0 || openStreams.has(key)) {
          return;
        }
        const subscription = connection.stream(method, ...args).subscribe({
          next: (value) => tell(key, (id) => ({ kind: "item", id, value })),
          error: (error) => ended(key, (id) => ({ kind: "failure", id, message: messageOf(error) })),
          complete: () => ended(key, (id) => ({ kind: "complete", id })),
        });
        openStreams.set(key, subscription);
      })
      .catch((error: unknown) => ended(key, (id) => ({ kind: "failure", id, message: messageOf(error) })));
  };

  return {
    join(tab: Tab) {
      tabs.add(tab);
    },
    announce(hub: string, state: ConnectionState) {
      for (const tab of tabs) {
        tab.post({ kind: "connection", hub, state });
      }
    },
    receive(tab: Tab, request: TabRequest) {
      switch (request.kind) {
        case "invoke":
          connected(request.hub)
            .then((connection) => connection.invoke(request.method, ...request.args))
            .then((value) => tab.post({ kind: "result", id: request.id, value }))
            .catch((error: unknown) => tab.post({ kind: "failure", id: request.id, message: messageOf(error) }));
          return;
        case "connect":
          connected(request.hub)
            .then(() => tab.post({ kind: "result", id: request.id, value: null }))
            .catch((error: unknown) => tab.post({ kind: "failure", id: request.id, message: messageOf(error) }));
          return;
        case "stream": {
          const key = streamKeyOf(request.hub, request.method, request.args);
          const { opensTheStream } = streams.watch(key, tab, request.id);
          if (opensTheStream || openStreams.has(key)) {
            close(key);
            open(key, request.hub, request.method, request.args);
          }
          return;
        }
        case "cancel":
          close(streams.stopWatching(tab, request.id).closesTheStream);
          return;
        case "leave":
          tabs.delete(tab);
          for (const key of streams.leaveEverything(tab)) {
            close(key);
          }
          return;
      }
    },
  };
}
