import type { HubConnection } from "@microsoft/signalr";
import { describe, expect, it } from "vitest";
import { sharedHubConnection } from "./sharedHubConnection";

function fakeHub(failingStarts = 0) {
  const handlers = {
    reconnecting: [] as (() => void)[],
    reconnected: [] as (() => void)[],
    closed: [] as (() => void)[],
  };
  const hub = {
    state: "Disconnected",
    starts: 0,
    start() {
      hub.starts += 1;
      if (failingStarts > 0) {
        failingStarts -= 1;
        return Promise.reject(new Error("gateway unreachable"));
      }
      hub.state = "Connected";
      return Promise.resolve();
    },
    onreconnecting: (handler: () => void) => handlers.reconnecting.push(handler),
    onreconnected: (handler: () => void) => handlers.reconnected.push(handler),
    onclose: (handler: () => void) => handlers.closed.push(handler),
    stops: 0,
    stop() {
      hub.stops += 1;
      return Promise.resolve();
    },
    close() {
      hub.state = "Disconnected";
      for (const handler of handlers.closed) {
        handler();
      }
    },
  };
  return { hub, handlers, asConnection: hub as unknown as HubConnection };
}

describe("a hub connection shared by the whole desk", () => {
  it("is built and started once however many parts of the desk ask for it", async () => {
    const fake = fakeHub();
    let builds = 0;
    const shared = sharedHubConnection(() => {
      builds += 1;
      return fake.asConnection;
    });

    const [first, second] = await Promise.all([shared.connected(), shared.connected()]);
    await shared.connected();

    expect(first).toBe(second);
    expect([builds, fake.hub.starts]).toEqual([1, 1]);
  });

  it("starts again once closed, and after an opening that failed", async () => {
    const fake = fakeHub(1);
    const shared = sharedHubConnection(() => fake.asConnection);

    await expect(shared.connected()).rejects.toThrow("gateway unreachable");
    await shared.connected();
    fake.hub.close();
    await shared.connected();

    expect(fake.hub.starts).toBe(3);
  });

  it("tells every part of the desk still listening when the connection drops, comes back or closes", async () => {
    const fake = fakeHub();
    const shared = sharedHubConnection(() => fake.asConnection);
    const heard: string[] = [];
    shared.onReconnecting(() => heard.push("chain reconnecting"));
    const stopFavourites = shared.onReconnected(() => heard.push("favourites resubscribe"));
    shared.onReconnected(() => heard.push("chain resubscribes"));
    shared.onClosed(() => heard.push("chain closed"));
    await shared.connected();

    for (const handler of fake.handlers.reconnecting) handler();
    stopFavourites();
    for (const handler of fake.handlers.reconnected) handler();
    fake.hub.close();

    expect(heard).toEqual(["chain reconnecting", "chain resubscribes", "chain closed"]);
    expect([fake.handlers.reconnecting.length, fake.handlers.reconnected.length, fake.handlers.closed.length]).toEqual([
      1, 1, 1,
    ]);
  });

  it("lets a listener stop listening while the others are being told", async () => {
    const fake = fakeHub();
    const shared = sharedHubConnection(() => fake.asConnection);
    const heard: string[] = [];
    const stopFirst = shared.onReconnected(() => {
      heard.push("first");
      stopFirst();
    });
    shared.onReconnected(() => heard.push("second"));
    await shared.connected();

    for (const handler of fake.handlers.reconnected) handler();
    for (const handler of fake.handlers.reconnected) handler();

    expect(heard).toEqual(["first", "second", "second"]);
  });

  it("closes the connection when the page goes away, so a leaving page never reconnects", async () => {
    const fake = fakeHub();
    const shared = sharedHubConnection(() => fake.asConnection);
    await shared.connected();

    globalThis.dispatchEvent(new Event("pagehide"));

    expect(fake.hub.stops).toBe(1);
  });
});
