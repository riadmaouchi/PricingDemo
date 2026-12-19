import type { HubConnection } from "@microsoft/signalr";
import { createHubBroker, type Tab } from "./hubBroker";
import { hubBuilders } from "./hubBuilders";
import type { TabRequest } from "./hubMessages";

type ConnectingScope = { onconnect: ((event: MessageEvent) => void) | null };

const connections = new Map<string, Promise<HubConnection>>();

const broker = createHubBroker((hub) => {
  const existing = connections.get(hub);
  if (existing) {
    return existing;
  }
  const build = hubBuilders[hub];
  if (!build) {
    return Promise.reject(new Error(`No hub ${hub}`));
  }
  const connection = build();
  connection.onreconnecting(() => broker.announce(hub, "reconnecting"));
  connection.onreconnected(() => broker.announce(hub, "reconnected"));
  connection.onclose(() => {
    connections.delete(hub);
    broker.announce(hub, "closed");
  });
  const started = connection.start().then(() => connection);
  started.catch(() => connections.delete(hub));
  connections.set(hub, started);
  return started;
});

(globalThis as unknown as ConnectingScope).onconnect = (event) => {
  const port = event.ports[0];
  if (!port) {
    return;
  }
  const tab: Tab = { post: (message) => port.postMessage(message) };
  broker.join(tab);
  port.onmessage = (message: MessageEvent<TabRequest>) => broker.receive(tab, message.data);
  port.start();
  port.postMessage({ kind: "ready" });
};
