import { afterEach, describe, expect, it, vi } from "vitest";
import type { SharedHubConnection } from "../chains/sharedHubConnection";
import { signalRQuoteRequestHub } from "./quoteRequestHub";

type Subscriber = { next: (value: unknown) => void; error: (error: unknown) => void; complete: () => void };

function fakeConnection(failingStarts = 0) {
  const streams: { method: string; args: unknown[]; subscriber: Subscriber; disposed: boolean }[] = [];
  const reconnected = new Set<() => void>();
  let starts = 0;
  const invoke = vi.fn(async (method: string, ...args: unknown[]) => `${method}:${args.join(",")}`);
  const connection: SharedHubConnection = {
    connected: async () => {
      starts += 1;
      if (starts <= failingStarts) {
        throw new Error("offline");
      }
      return {
        invoke,
        stream: (method: string, ...args: unknown[]) => ({
          subscribe: (subscriber: Subscriber) => {
            const entry = { method, args, subscriber, disposed: false };
            streams.push(entry);
            return {
              dispose: () => {
                entry.disposed = true;
              },
            };
          },
        }),
      } as never;
    },
    onReconnecting: () => () => {},
    onReconnected: (listener) => {
      reconnected.add(listener);
      return () => reconnected.delete(listener);
    },
    onClosed: () => () => {},
  };
  return {
    connection,
    streams,
    invoke,
    reconnect: () => {
      for (const listener of [...reconnected]) {
        listener();
      }
    },
    listeners: () => reconnected.size,
  };
}

const settled = () => vi.advanceTimersByTimeAsync(0);

describe("the quote request hub of a tab", () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  it("calls a method of the hub through the shared connection", async () => {
    const { connection, invoke } = fakeConnection();

    await expect(
      signalRQuoteRequestHub(connection).call("CancelQuoteStream" as never, "request-1" as never),
    ).resolves.toBe("CancelQuoteStream:request-1");
    expect(invoke).toHaveBeenCalledTimes(1);
  });

  it("watches a stream, watches it again after a reconnection and stops for good when asked", async () => {
    vi.useFakeTimers();
    const fake = fakeConnection();
    const items: unknown[] = [];
    const stop = signalRQuoteRequestHub(fake.connection).watch(
      "WatchQuoteStream" as never,
      ["request-1"] as never,
      (item) => items.push(item),
      () => {},
    );
    await settled();
    fake.streams[0]?.subscriber.next({ Version: 1 });

    fake.reconnect();
    await settled();
    fake.streams[1]?.subscriber.next({ Version: 2 });

    expect(items).toEqual([{ Version: 1 }, { Version: 2 }]);
    expect(fake.streams.map((stream) => [stream.method, stream.args, stream.disposed])).toEqual([
      ["WatchQuoteStream", ["request-1"], true],
      ["WatchQuoteStream", ["request-1"], false],
    ]);
    stop();
    expect(fake.streams[1]?.disposed).toBe(true);
    expect(fake.listeners()).toBe(0);
  });

  it("ends and watches again a second later when the stream fails or the hub cannot be reached, never once stopped", async () => {
    vi.useFakeTimers();
    const fake = fakeConnection(1);
    const ended = vi.fn();
    const stop = signalRQuoteRequestHub(fake.connection).watch(
      "WatchQuoteStream" as never,
      ["request-1"] as never,
      () => {},
      ended,
    );
    await settled();
    expect(ended).toHaveBeenCalledTimes(1);
    expect(fake.streams).toHaveLength(0);

    await vi.advanceTimersByTimeAsync(1_000);
    expect(fake.streams).toHaveLength(1);
    fake.streams[0]?.subscriber.error(new Error("stream cut"));
    expect(ended).toHaveBeenCalledTimes(2);
    await vi.advanceTimersByTimeAsync(1_000);
    expect(fake.streams).toHaveLength(2);

    fake.streams[1]?.subscriber.complete();
    expect(ended).toHaveBeenCalledTimes(3);
    stop();
    fake.streams[1]?.subscriber.error(new Error("late"));
    await vi.advanceTimersByTimeAsync(5_000);
    expect(fake.streams).toHaveLength(2);
  });

  it("opens nothing when stopped before the connection is ready", async () => {
    vi.useFakeTimers();
    const fake = fakeConnection();
    const stop = signalRQuoteRequestHub(fake.connection).watch(
      "WatchQuoteStream" as never,
      ["request-1"] as never,
      () => {},
      () => {},
    );
    stop();
    await settled();

    expect(fake.streams).toHaveLength(0);
  });
});
