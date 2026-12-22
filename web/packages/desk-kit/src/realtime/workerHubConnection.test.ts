import { describe, expect, it, vi } from "vitest";
import {
  deskHubConnection,
  sharedWorkerHub,
  sharesHubsBetweenTabs,
  workerReaches,
  workerReadiness,
} from "./deskHubConnection";
import type { TabRequest, WorkerMessage } from "./hubMessages";
import { type WorkerPort, workerHubConnection } from "./workerHubConnection";

function fakePort() {
  const sent: TabRequest[] = [];
  const listeners: ((event: { data: WorkerMessage }) => void)[] = [];
  const port: WorkerPort = {
    postMessage: (request) => sent.push(request),
    addEventListener: (_type, received) => {
      listeners.push(received);
    },
  };
  return {
    port,
    sent,
    deliver: (message: WorkerMessage) => {
      for (const listener of [...listeners]) {
        listener({ data: message });
      }
    },
  };
}

function sequentialIds() {
  let next = 0;
  return () => `id-${++next}`;
}

describe("a tab talking to the shared worker", () => {
  it("sends a call and resolves or rejects it with the answer of the worker", async () => {
    const { port, sent, deliver } = fakePort();
    const connection = await workerHubConnection(port, "/hubs/a", sequentialIds()).connected();

    const answered = connection.invoke("DescribeVenues", "BTC");
    const refused = connection.invoke("Fails");
    deliver({ kind: "result", id: "id-1", value: ["deribit"] });
    deliver({ kind: "failure", id: "id-2", message: "refused" });

    await expect(answered).resolves.toEqual(["deribit"]);
    await expect(refused).rejects.toThrow("refused");
    expect(sent).toEqual([
      { kind: "invoke", id: "id-1", hub: "/hubs/a", method: "DescribeVenues", args: ["BTC"] },
      { kind: "invoke", id: "id-2", hub: "/hubs/a", method: "Fails", args: [] },
    ]);
  });

  it("streams the items of a subscription until it completes, fails or is disposed", async () => {
    const { port, sent, deliver } = fakePort();
    const connection = await workerHubConnection(port, "/hubs/a", sequentialIds()).connected();
    const [board, spot, gone] = [
      { next: vi.fn(), error: vi.fn(), complete: vi.fn() },
      { next: vi.fn(), error: vi.fn(), complete: vi.fn() },
      { next: vi.fn(), error: vi.fn(), complete: vi.fn() },
    ];
    connection.stream("WatchBoard", "BTC").subscribe(board);
    connection.stream("WatchSpot", "BTC").subscribe(spot);
    const goneSubscription = connection.stream("WatchGone").subscribe(gone);

    deliver({ kind: "item", id: "id-1", value: 1 });
    deliver({ kind: "complete", id: "id-1" });
    deliver({ kind: "failure", id: "id-2", message: "hub closed" });
    goneSubscription.dispose();
    goneSubscription.dispose();
    deliver({ kind: "item", id: "id-3", value: 3 });
    deliver({ kind: "item", id: "unknown", value: 9 });

    expect(board.next).toHaveBeenCalledWith(1);
    expect(board.complete).toHaveBeenCalled();
    expect(spot.error).toHaveBeenCalledWith(new Error("hub closed"));
    expect(gone.next).not.toHaveBeenCalled();
    expect(sent.filter((request) => request.kind === "cancel")).toEqual([{ kind: "cancel", id: "id-3" }]);
  });

  it("tells the listeners of its own hub when the shared connection reconnects or closes", () => {
    const { port, deliver } = fakePort();
    const hub = workerHubConnection(port, "/hubs/a", sequentialIds());
    const [reconnecting, reconnected, closed] = [vi.fn(), vi.fn(), vi.fn()];
    hub.onReconnecting(reconnecting);
    const stop = hub.onReconnected(reconnected);
    hub.onClosed(closed);

    deliver({ kind: "connection", hub: "/hubs/a", state: "reconnecting" });
    deliver({ kind: "connection", hub: "/hubs/other", state: "closed" });
    stop();
    deliver({ kind: "connection", hub: "/hubs/a", state: "reconnected" });
    deliver({ kind: "connection", hub: "/hubs/a", state: "closed" });

    expect(reconnecting).toHaveBeenCalledTimes(1);
    expect(reconnected).not.toHaveBeenCalled();
    expect(closed).toHaveBeenCalledTimes(1);
  });

  it("uses the worker once it says it is ready and has reached the hub, and its own connection when it never does or the browser has none", async () => {
    const { port, sent, deliver } = fakePort();
    const ready = workerReadiness(port, 50);
    deliver({ kind: "ready" });
    const viaWorker = deskHubConnection(
      "/hubs/a",
      () => {
        throw new Error("never built");
      },
      { port, ready },
    );
    const reconnecting = vi.fn();
    viaWorker.onReconnecting(reconnecting);
    const stopped = vi.fn();
    viaWorker.onClosed(stopped)();
    const connecting = viaWorker.connected();
    await vi.waitFor(() => expect(sent).toEqual([{ kind: "connect", id: expect.any(String), hub: "/hubs/a" }]));
    deliver({ kind: "result", id: (sent[0] as { id: string }).id, value: null });
    void (await connecting).invoke("Ping");
    deliver({ kind: "connection", hub: "/hubs/a", state: "reconnecting" });
    deliver({ kind: "connection", hub: "/hubs/a", state: "closed" });

    expect(sent.slice(1)).toEqual([
      { kind: "invoke", id: expect.any(String), hub: "/hubs/a", method: "Ping", args: [] },
    ]);
    expect(reconnecting).toHaveBeenCalledTimes(1);
    expect(stopped).not.toHaveBeenCalled();

    const silent = fakePort();
    const build = vi.fn(
      () =>
        ({ start: vi.fn(async () => {}), onreconnecting: vi.fn(), onreconnected: vi.fn(), onclose: vi.fn() }) as never,
    );
    const fallback = deskHubConnection("/hubs/a", build, {
      port: silent.port,
      ready: workerReadiness(silent.port, 10),
    });
    await fallback.connected();
    expect(build).toHaveBeenCalledTimes(1);
    expect(silent.sent).toEqual([]);

    expect(sharedWorkerHub({}, false)).toBeNull();
  });

  it("opens its own connection when the worker is ready but cannot reach the hub, as when its socket refuses the certificate", async () => {
    const { port, sent, deliver } = fakePort();
    deliver({ kind: "ready" });
    const build = vi.fn(
      () =>
        ({ start: vi.fn(async () => {}), onreconnecting: vi.fn(), onreconnected: vi.fn(), onclose: vi.fn() }) as never,
    );
    const connection = deskHubConnection("/hubs/a", build, { port, ready: Promise.resolve(true) });

    const connecting = connection.connected();
    await vi.waitFor(() => expect(sent).toHaveLength(1));
    deliver({ kind: "failure", id: (sent[0] as { id: string }).id, message: "WebSocket failed to connect" });
    await connecting;

    expect(build).toHaveBeenCalledTimes(1);
  });

  it("gives the worker a while to reach the hub, and only the answer to its own question counts", async () => {
    const { port, sent, deliver } = fakePort();

    const reaches = workerReaches(port, "/hubs/a", 1_000, "mine");
    deliver({ kind: "result", id: "another", value: null });
    deliver({ kind: "item", id: "mine", value: 1 });
    deliver({ kind: "result", id: "mine", value: null });

    expect(sent).toEqual([{ kind: "connect", id: "mine", hub: "/hubs/a" }]);
    await expect(reaches).resolves.toBe(true);
    await expect(workerReaches(fakePort().port, "/hubs/a", 5, "silent")).resolves.toBe(false);
  });

  it("creates the shared worker on the first use of a hub, never when its module loads, so Trusted Types is in place", async () => {
    const build = vi.fn(
      () =>
        ({ start: vi.fn(async () => {}), onreconnecting: vi.fn(), onreconnected: vi.fn(), onclose: vi.fn() }) as never,
    );
    const workerOnFirstUse = vi.fn(() => null);

    const connection = deskHubConnection("/hubs/a", build, workerOnFirstUse);

    expect(workerOnFirstUse).not.toHaveBeenCalled();
    await connection.connected();
    await connection.connected();
    expect(workerOnFirstUse).toHaveBeenCalledTimes(1);
    expect(build).toHaveBeenCalledTimes(1);
  });

  it("shares hubs between tabs only in a browser whose shared worker the end-to-end tests prove, Chromium", () => {
    const SharedWorker = vi.fn();

    expect(sharesHubsBetweenTabs({ SharedWorker, navigator: { userAgentData: { brands: [] } } })).toBe(true);
    expect(sharesHubsBetweenTabs({ SharedWorker, navigator: {} })).toBe(false);
    expect(sharesHubsBetweenTabs({ navigator: { userAgentData: { brands: [] } } })).toBe(false);
  });

  it("never starts the shared worker of a page that connects on its own, as the client site does", async () => {
    vi.resetModules();
    const fresh = await import("./deskHubConnection");
    const SharedWorker = vi.fn();

    fresh.connectWithoutSharedWorker();

    expect(fresh.sharedWorkerHub({ SharedWorker }, false)).toBeNull();
    expect(SharedWorker).not.toHaveBeenCalled();
  });
});
