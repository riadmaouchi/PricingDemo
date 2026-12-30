import { describe, expect, it, vi } from "vitest";
import { type BrokeredHub, createHubBroker, type Tab } from "./hubBroker";
import type { WorkerMessage } from "./hubMessages";

function fakeHub() {
  const streams: {
    method: string;
    args: unknown[];
    subscriber: Parameters<ReturnType<BrokeredHub["stream"]>["subscribe"]>[0];
    disposed: boolean;
  }[] = [];
  const hub: BrokeredHub = {
    invoke: vi.fn(async (method: string, ...args: unknown[]) => {
      if (method === "Fails") {
        throw new Error("refused");
      }
      return `${method}(${args.join(",")})`;
    }),
    stream: (method, ...args) => ({
      subscribe: (subscriber) => {
        const entry = { method, args, subscriber, disposed: false };
        streams.push(entry);
        return {
          dispose: () => {
            entry.disposed = true;
          },
        };
      },
    }),
  };
  return { hub, streams };
}

function tab(): Tab & { received: WorkerMessage[] } {
  const received: WorkerMessage[] = [];
  return { received, post: (message) => received.push(message) };
}

const settled = () => new Promise((resolve) => setTimeout(resolve, 0));

describe("hub broker of the shared worker", () => {
  it("relays a call of a tab and its answer or its failure", async () => {
    const { hub } = fakeHub();
    const broker = createHubBroker(async () => hub);
    const first = tab();

    broker.receive(first, { kind: "invoke", id: "1", hub: "/hubs/a", method: "DescribeVenues", args: ["BTC"] });
    broker.receive(first, { kind: "invoke", id: "2", hub: "/hubs/a", method: "Fails", args: [] });
    await settled();

    expect(first.received).toEqual([
      { kind: "result", id: "1", value: "DescribeVenues(BTC)" },
      { kind: "failure", id: "2", message: "refused" },
    ]);
  });

  it("tells a tab whether it reached a hub, so the tab connects on its own when the worker cannot", async () => {
    const { hub } = fakeHub();
    const broker = createHubBroker(async (path) => {
      if (path === "/hubs/unreachable") {
        throw new Error("WebSocket failed to connect");
      }
      return hub;
    });
    const first = tab();

    broker.receive(first, { kind: "connect", id: "1", hub: "/hubs/a" });
    broker.receive(first, { kind: "connect", id: "2", hub: "/hubs/unreachable" });
    await settled();

    expect(first.received).toEqual([
      { kind: "result", id: "1", value: null },
      { kind: "failure", id: "2", message: "WebSocket failed to connect" },
    ]);
  });

  it("opens one stream for every tab watching it and sends each item to all of them", async () => {
    const { hub, streams } = fakeHub();
    const broker = createHubBroker(async () => hub);
    const [first, second] = [tab(), tab()];

    broker.receive(first, { kind: "stream", id: "s1", hub: "/hubs/a", method: "WatchBoard", args: ["BTC"] });
    broker.receive(second, { kind: "stream", id: "s9", hub: "/hubs/a", method: "WatchBoard", args: ["BTC"] });
    await settled();
    streams[0]?.subscriber.next({ sequence: 1 });

    expect(streams).toHaveLength(1);
    expect(first.received).toEqual([{ kind: "item", id: "s1", value: { sequence: 1 } }]);
    expect(second.received).toEqual([{ kind: "item", id: "s9", value: { sequence: 1 } }]);
  });

  it("starts the stream again when a tab joins it later, so that tab gets a whole picture and not only what changes", async () => {
    const { hub, streams } = fakeHub();
    const broker = createHubBroker(async () => hub);
    const [first, second] = [tab(), tab()];
    const board = { hub: "/hubs/a", method: "WatchBoard", args: ["BTC"] };
    broker.receive(first, { kind: "stream", id: "s1", ...board });
    await settled();
    streams[0]?.subscriber.next("whole picture");
    streams[0]?.subscriber.next("change");

    broker.receive(second, { kind: "stream", id: "s2", ...board });
    await settled();
    streams[1]?.subscriber.next("whole picture");

    expect(streams.map((stream) => stream.disposed)).toEqual([true, false]);
    expect(second.received).toEqual([{ kind: "item", id: "s2", value: "whole picture" }]);
    expect(first.received.at(-1)).toEqual({ kind: "item", id: "s1", value: "whole picture" });
    broker.receive(first, { kind: "cancel", id: "s1" });
    broker.receive(second, { kind: "cancel", id: "s2" });
    expect(streams.map((stream) => stream.disposed)).toEqual([true, true]);
  });

  it("opens a stream once when it is left and watched again before the hub answers", async () => {
    const { hub, streams } = fakeHub();
    const broker = createHubBroker(async () => hub);
    const first = tab();
    const board = { hub: "/hubs/a", method: "WatchBoard", args: ["BTC"] };

    broker.receive(first, { kind: "stream", id: "s1", ...board });
    broker.receive(first, { kind: "cancel", id: "s1" });
    broker.receive(first, { kind: "stream", id: "s2", ...board });
    await settled();

    expect(streams).toHaveLength(1);
  });

  it("closes the stream with its last watcher, and everything a tab watched when it leaves", async () => {
    const { hub, streams } = fakeHub();
    const broker = createHubBroker(async () => hub);
    const [first, second] = [tab(), tab()];
    broker.receive(first, { kind: "stream", id: "s1", hub: "/hubs/a", method: "WatchBoard", args: ["BTC"] });
    broker.receive(second, { kind: "stream", id: "s2", hub: "/hubs/a", method: "WatchBoard", args: ["BTC"] });
    broker.receive(second, { kind: "stream", id: "s3", hub: "/hubs/a", method: "WatchSpot", args: ["ETH"] });
    await settled();

    broker.receive(first, { kind: "cancel", id: "s1" });
    expect(streams[0]?.disposed).toBe(false);
    broker.receive(second, { kind: "leave" });
    expect(streams.map((stream) => stream.disposed)).toEqual([true, true]);
  });

  it("tells every watcher when a stream ends or fails, and a stream nobody watches any more is never opened", async () => {
    const { hub, streams } = fakeHub();
    const broker = createHubBroker(async () => hub);
    const [first, second] = [tab(), tab()];
    broker.receive(first, { kind: "stream", id: "s1", hub: "/hubs/a", method: "WatchBoard", args: ["BTC"] });
    broker.receive(second, { kind: "stream", id: "s2", hub: "/hubs/a", method: "WatchSpot", args: ["BTC"] });
    broker.receive(second, { kind: "stream", id: "s4", hub: "/hubs/a", method: "WatchGone", args: [] });
    broker.receive(second, { kind: "cancel", id: "s4" });
    await settled();

    streams[0]?.subscriber.complete();
    streams[1]?.subscriber.error(new Error("hub closed"));

    expect(streams.map((stream) => stream.method)).toEqual(["WatchBoard", "WatchSpot"]);
    expect(first.received).toEqual([{ kind: "complete", id: "s1" }]);
    expect(second.received).toEqual([{ kind: "failure", id: "s2", message: "hub closed" }]);
  });

  it("fails the watchers of a stream whose hub cannot connect, and announces connection changes to every tab", async () => {
    const broker = createHubBroker(async () => Promise.reject(new Error("offline")));
    const [first, second] = [tab(), tab()];
    broker.join(first);
    broker.join(second);
    broker.receive(first, { kind: "stream", id: "s1", hub: "/hubs/a", method: "WatchBoard", args: [] });
    await settled();
    broker.announce("/hubs/a", "reconnecting");
    broker.receive(second, { kind: "leave" });
    broker.announce("/hubs/a", "reconnected");

    expect(first.received).toEqual([
      { kind: "failure", id: "s1", message: "offline" },
      { kind: "connection", hub: "/hubs/a", state: "reconnecting" },
      { kind: "connection", hub: "/hubs/a", state: "reconnected" },
    ]);
    expect(second.received).toEqual([{ kind: "connection", hub: "/hubs/a", state: "reconnecting" }]);
  });
});
