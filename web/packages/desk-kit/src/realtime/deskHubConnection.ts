import type { HubConnection } from "@microsoft/signalr";
import { type SharedHubConnection, sharedHubConnection } from "../chains/sharedHubConnection";
import { type WorkerPort, workerHubConnection } from "./workerHubConnection";

export type SharedWorkerHub = { port: WorkerPort; ready: Promise<boolean> };

export const workerReadyTimeoutInMilliseconds = 3_000;

export const workerHubTimeoutInMilliseconds = 10_000;

let sharedHub: SharedWorkerHub | null | undefined;

export function connectWithoutSharedWorker(): void {
  sharedHub ??= null;
}

export function workerReadiness(
  port: WorkerPort,
  timeoutInMilliseconds = workerReadyTimeoutInMilliseconds,
): Promise<boolean> {
  return new Promise((resolve) => {
    const timeout = setTimeout(() => resolve(false), timeoutInMilliseconds);
    port.addEventListener("message", ({ data }) => {
      if (data.kind === "ready") {
        clearTimeout(timeout);
        resolve(true);
      }
    });
  });
}

type WorkerScope = {
  SharedWorker?: unknown;
  addEventListener?: typeof addEventListener;
  navigator?: object;
};

export function sharesHubsBetweenTabs(scope: WorkerScope): boolean {
  return scope.SharedWorker !== undefined && scope.navigator !== undefined && "userAgentData" in scope.navigator;
}

export function sharedWorkerHub(
  scope: WorkerScope = globalThis,
  isTest = import.meta.env.MODE === "test",
): SharedWorkerHub | null {
  if (sharedHub !== undefined) {
    return sharedHub;
  }
  sharedHub = null;
  if (isTest || !sharesHubsBetweenTabs(scope)) {
    return sharedHub;
  }
  try {
    const worker = new SharedWorker(new URL("./hubWorker.ts", import.meta.url), {
      type: "module",
      name: "desk-hubs",
    });
    const port = worker.port as unknown as WorkerPort;
    const ready = workerReadiness(port);
    worker.port.start();
    scope.addEventListener?.("pagehide", () => worker.port.postMessage({ kind: "leave" }));
    sharedHub = { port, ready };
  } catch {
    sharedHub = null;
  }
  return sharedHub;
}

export function workerReaches(
  port: WorkerPort,
  hub: string,
  timeoutInMilliseconds = workerHubTimeoutInMilliseconds,
  id: string = crypto.randomUUID(),
): Promise<boolean> {
  return new Promise((resolve) => {
    const timeout = setTimeout(() => resolve(false), timeoutInMilliseconds);
    port.addEventListener("message", ({ data }) => {
      if ((data.kind === "result" || data.kind === "failure") && data.id === id) {
        clearTimeout(timeout);
        resolve(data.kind === "result");
      }
    });
    port.postMessage({ kind: "connect", id, hub });
  });
}

type ListenerKind = "onReconnecting" | "onReconnected" | "onClosed";

function connectionThrough(
  worker: SharedWorkerHub | null,
  hub: string,
  build: () => HubConnection | Promise<HubConnection>,
): Promise<SharedHubConnection> {
  if (worker === null) {
    return Promise.resolve(sharedHubConnection(build));
  }
  return worker.ready
    .then((isReady) => isReady && workerReaches(worker.port, hub))
    .then((reaches) => (reaches ? workerHubConnection(worker.port, hub) : sharedHubConnection(build)));
}

export function deskHubConnection(
  hub: string,
  build: () => HubConnection | Promise<HubConnection>,
  worker: SharedWorkerHub | null | (() => SharedWorkerHub | null) = () => sharedWorkerHub(),
): SharedHubConnection {
  const workerOnFirstUse = typeof worker === "function" ? worker : () => worker;
  let chosen: Promise<SharedHubConnection> | null = null;
  const choose = () => {
    chosen ??= connectionThrough(workerOnFirstUse(), hub, build);
    return chosen;
  };
  const forward = (kind: ListenerKind) => (listener: () => void) => {
    let stop = () => {};
    let isStopped = false;
    void choose().then((connection) => {
      if (!isStopped) {
        stop = connection[kind](listener);
      }
    });
    return () => {
      isStopped = true;
      stop();
    };
  };
  return {
    connected: () => choose().then((connection) => connection.connected()),
    onReconnecting: forward("onReconnecting"),
    onReconnected: forward("onReconnected"),
    onClosed: forward("onClosed"),
  };
}
