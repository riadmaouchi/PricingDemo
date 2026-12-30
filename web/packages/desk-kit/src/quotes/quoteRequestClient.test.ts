import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

type Observer = { next: (item: unknown) => void; error: (error: unknown) => void; complete: () => void };

const hub = vi.hoisted(() => ({
  subscriptions: [] as { method: string; args: unknown[]; observer: Observer; disposed: boolean }[],
  reconnected: [] as (() => void)[],
  invocations: [] as { method: string; args: unknown[] }[],
  connections: [] as { state: string }[],
  starts: 0,
  failingStarts: 0,
}));

vi.mock("@microsoft/signalr", () => {
  class FakeHubConnection {
    state = "Connected";
    constructor() {
      hub.connections.push(this);
    }
    start = () => {
      hub.starts += 1;
      if (hub.failingStarts > 0) {
        hub.failingStarts -= 1;
        return Promise.reject(new Error("gateway unreachable"));
      }
      this.state = "Connected";
      return Promise.resolve();
    };
    invoke(method: string, ...args: unknown[]) {
      hub.invocations.push({ method, args });
      return Promise.resolve(method === "HaltQuoting" ? 3 : `${method} answered`);
    }
    onreconnected(callback: () => void) {
      hub.reconnected.push(callback);
    }
    onreconnecting() {}
    onclose() {}
    stream(method: string, ...args: unknown[]) {
      return {
        subscribe(observer: Observer) {
          const subscription = { method, args, observer, disposed: false };
          hub.subscriptions.push(subscription);
          return {
            dispose() {
              subscription.disposed = true;
            },
          };
        },
      };
    }
  }
  class HubConnectionBuilder {
    withUrl() {
      return this;
    }
    withHubProtocol() {
      return this;
    }
    withAutomaticReconnect() {
      return this;
    }
    configureLogging() {
      return this;
    }
    build() {
      return new FakeHubConnection();
    }
  }
  return {
    HubConnectionBuilder,
    HubConnectionState: { Disconnected: "Disconnected" },
    HttpTransportType: { WebSockets: 1 },
    LogLevel: { Warning: 3 },
  };
});

vi.mock("@microsoft/signalr-protocol-msgpack", () => ({ MessagePackHubProtocol: class {} }));

const { signalRQuoteRequestClient: clientOver } = await import("./quoteRequestClient");
const { signalRQuoteRequestHub } = await import("./quoteRequestHub");
const { sharedHubConnection } = await import("../chains/sharedHubConnection");
const { buildQuoteRequestHub } = await import("../realtime/hubBuilders");
const signalRQuoteRequestClient = () => clientOver(signalRQuoteRequestHub(sharedHubConnection(buildQuoteRequestHub)));

async function settled() {
  await new Promise((resolve) => setTimeout(resolve, 0));
}

describe("quote request client", () => {
  beforeEach(() => {
    hub.subscriptions.length = 0;
    hub.reconnected.length = 0;
    hub.invocations.length = 0;
    hub.connections.length = 0;
    hub.starts = 0;
    hub.failingStarts = 0;
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("follows a stream again after an error, then keeps delivering its views", async () => {
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    const views: unknown[] = [];
    const client = signalRQuoteRequestClient();
    client.watchStream(
      "request-1",
      (view) => views.push(view),
      () => {},
    );
    await vi.waitFor(() => expect(hub.subscriptions).toHaveLength(1));

    hub.subscriptions[0]?.observer.error(new Error("connection lost"));
    await vi.advanceTimersByTimeAsync(1_000);

    await vi.waitFor(() => expect(hub.subscriptions).toHaveLength(2));
    hub.subscriptions[1]?.observer.next({ Status: "Cancelled" });
    expect(views).toEqual([{ Status: "Cancelled" }]);
    expect(hub.subscriptions[1]?.args).toEqual(["request-1"]);
  });

  it("does not follow again a stream that ended because the request is settled", async () => {
    const client = signalRQuoteRequestClient();
    client.watchStream(
      "request-1",
      () => {},
      () => {},
    );
    await vi.waitFor(() => expect(hub.subscriptions).toHaveLength(1));

    hub.subscriptions[0]?.observer.complete();
    await settled();

    expect(hub.subscriptions).toHaveLength(1);
  });

  it("follows every watched stream again once the connection is back, and forgets the ones no longer watched", async () => {
    const client = signalRQuoteRequestClient();
    const stopWatchingTheFirst = client.watchStream(
      "request-1",
      () => {},
      () => {},
    );
    client.watchBlotter(() => {});
    await vi.waitFor(() => expect(hub.subscriptions).toHaveLength(2));
    stopWatchingTheFirst();

    for (const reconnected of hub.reconnected) {
      reconnected();
    }

    await vi.waitFor(() => expect(hub.subscriptions).toHaveLength(3));
    expect(hub.subscriptions[2]?.method).toBe("WatchBlotter");
    expect(hub.subscriptions[1]?.disposed).toBe(true);
  });

  it("sends each request to its hub method with the arguments the gateway expects", async () => {
    const client = signalRQuoteRequestClient();
    const option = {
      optionId: "call-1",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 60_000,
      right: "Call" as const,
    };

    expect(await client.requestStream(option, "10")).toBe("RequestStream answered");
    await client.requestStrategy(
      "Calendar spread",
      option,
      [
        { optionId: "call-1", strike: 60_000, right: "Call", ratio: 1, direction: "Buy" },
        { optionId: "call-2", strike: 60_000, right: "Call", ratio: 1, direction: "Sell", expiryDate: "2027-01-29" },
      ],
      "5",
    );
    await client.accept("request-1", 7, "Buy", "1250.5");
    await client.cancel("request-1");
    await client.adjustAutomaticPricing("request-1", 3, -1);
    await client.priceManually("request-1", "1200", null);
    await client.pull("request-1");
    await client.resume("request-1");
    await client.reject("request-1", "too large");
    await client.takeOn("request-1");
    await client.handOver("request-1", "bob");
    await client.release("request-1");
    expect(await client.haltQuoting("venue outage")).toBe(3);
    await client.resumeQuoting();
    expect(await client.askLimitRaise("NetVega", "400000", "client block")).toBe("AskLimitRaise answered");
    await client.approveLimitRaise("raise-1");
    await client.endLimitRaise("raise-1");
    await client.describeDesk();

    expect(hub.invocations).toEqual([
      { method: "RequestStream", args: ["call-1", "BTC", "2026-12-25", "60000", "Call", "10", false] },
      {
        method: "RequestStrategy",
        args: [
          "Calendar spread",
          "BTC",
          "2026-12-25",
          [
            { OptionId: "call-1", Strike: "60000", Right: "Call", Ratio: 1, Direction: "Buy", ExpiryDate: null },
            {
              OptionId: "call-2",
              Strike: "60000",
              Right: "Call",
              Ratio: 1,
              Direction: "Sell",
              ExpiryDate: "2027-01-29",
            },
          ],
          "5",
          false,
        ],
      },
      { method: "Accept", args: ["request-1", 7, "Buy", "1250.5"] },
      { method: "Cancel", args: ["request-1"] },
      { method: "AdjustAutomaticPricing", args: ["request-1", 3, -1] },
      { method: "PriceManually", args: ["request-1", "1200", null] },
      { method: "Pull", args: ["request-1"] },
      { method: "Resume", args: ["request-1"] },
      { method: "Reject", args: ["request-1", "too large"] },
      { method: "TakeOn", args: ["request-1"] },
      { method: "HandOver", args: ["request-1", "bob"] },
      { method: "Release", args: ["request-1"] },
      { method: "HaltQuoting", args: ["venue outage"] },
      { method: "ResumeQuoting", args: [] },
      { method: "AskLimitRaise", args: ["NetVega", "400000", "client block"] },
      { method: "ApproveLimitRaise", args: ["raise-1"] },
      { method: "EndLimitRaise", args: ["raise-1"] },
      { method: "DescribeDesk", args: [] },
    ]);
  });

  it("sends the hedge orders of the trader to their hub methods", async () => {
    const client = signalRQuoteRequestClient();

    const hedge = {
      UnderlyingSymbol: "BTC",
      Side: "Sell",
      Units: "2.5",
      Strategy: "Resting",
      DurationInMinutes: 45,
      LimitPrice: "46800.5",
      ParticipationRate: null,
      ShownSize: "0.5",
    };
    await client.startHedgeOrder(hedge);
    await client.pauseHedgeOrder("order-1");
    await client.resumeHedgeOrder("order-1");
    await client.cancelHedgeOrder("order-1");
    expect(await client.describeHedgeOrders()).toBe("DescribeHedgeOrders answered");

    expect(hub.invocations).toEqual([
      { method: "StartHedgeOrder", args: [hedge] },
      { method: "PauseHedgeOrder", args: ["order-1"] },
      { method: "ResumeHedgeOrder", args: ["order-1"] },
      { method: "CancelHedgeOrder", args: ["order-1"] },
      { method: "DescribeHedgeOrders", args: [] },
    ]);
  });

  it("reads the value at risk of the desk from its hub method", async () => {
    expect(await signalRQuoteRequestClient().describeValueAtRisk()).toBe("DescribeValueAtRisk answered");

    expect(hub.invocations).toEqual([{ method: "DescribeValueAtRisk", args: [] }]);
  });

  it("reads the result of the hedges since an instant from its hub method", async () => {
    expect(await signalRQuoteRequestClient().describeHedgeResult(1_800)).toBe("DescribeHedgeResult answered");

    expect(hub.invocations).toEqual([{ method: "DescribeHedgeResult", args: [1_800] }]);
  });

  it("reads the stress of the desk from its hub method", async () => {
    expect(await signalRQuoteRequestClient().describeDeskStress()).toBe("DescribeDeskStress answered");

    expect(hub.invocations).toEqual([{ method: "DescribeDeskStress", args: [] }]);
  });

  it("asks its hub method for the hedges of an underlying", async () => {
    expect(await signalRQuoteRequestClient().proposeStressHedges("BTC")).toBe("ProposeStressHedges answered");

    expect(hub.invocations).toEqual([{ method: "ProposeStressHedges", args: ["BTC"] }]);
  });

  it("asks its hub method what a hedge would cost", async () => {
    expect(await signalRQuoteRequestClient().estimateHedgeCost("BTC", "Sell", "1.5", 30)).toBe(
      "EstimateHedgeCost answered",
    );

    expect(hub.invocations).toEqual([{ method: "EstimateHedgeCost", args: ["BTC", "Sell", "1.5", 30] }]);
  });

  it("asks its hub method for the risk a request would leave", async () => {
    expect(await signalRQuoteRequestClient().describeTradeRisk("request-1")).toBe("DescribeTradeRisk answered");

    expect(hub.invocations).toEqual([{ method: "DescribeTradeRisk", args: ["request-1"] }]);
  });

  it("sends the parent orders of the client to their hub methods", async () => {
    const client = signalRQuoteRequestClient();
    const option = {
      optionId: "call-1",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 60_000,
      right: "Call" as const,
    };

    await client.startParentOrder(option, "Sell", "2.5", "0.1", 90, "1250.5");
    expect(await client.describeParentOrders()).toBe("DescribeParentOrders answered");
    expect(await client.stopOwnParentOrder("order-1")).toBe("StopOwnParentOrder answered");

    expect(hub.invocations).toEqual([
      {
        method: "StartParentOrder",
        args: ["call-1", "BTC", "2026-12-25", "60000", "Call", "Sell", "2.5", "0.1", 90, "1250.5"],
      },
      { method: "DescribeParentOrders", args: [] },
      { method: "StopOwnParentOrder", args: ["order-1"] },
    ]);
  });

  it("sends the parent orders the trader steers to their hub methods", async () => {
    const client = signalRQuoteRequestClient();

    await client.describeDeskParentOrders();
    await client.pauseParentOrder("order-1");
    await client.resumeParentOrder("order-1");
    await client.stopParentOrder("order-1");

    expect(hub.invocations).toEqual([
      { method: "DescribeDeskParentOrders", args: [] },
      { method: "PauseParentOrder", args: ["order-1"] },
      { method: "ResumeParentOrder", args: ["order-1"] },
      { method: "StopParentOrder", args: ["order-1"] },
    ]);
  });

  it("opens one connection for every call, opens it again once it is lost, and after a failed opening", async () => {
    const client = signalRQuoteRequestClient();

    await client.pull("request-1");
    await client.resume("request-1");
    expect([hub.connections.length, hub.starts]).toEqual([1, 1]);

    const [connection] = hub.connections;
    if (connection) {
      connection.state = "Disconnected";
    }
    await client.pull("request-1");
    expect(hub.starts).toBe(2);

    if (connection) {
      connection.state = "Disconnected";
    }
    hub.failingStarts = 1;
    await expect(client.pull("request-1")).rejects.toThrow("gateway unreachable");
    await client.pull("request-1");
    expect([hub.connections.length, hub.starts]).toEqual([1, 4]);
  });

  it("ends a watch whose connection cannot open, then tries again", async () => {
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    hub.failingStarts = 1;
    const ends: string[] = [];
    const client = signalRQuoteRequestClient();

    client.watchBlotter(() => {});
    client.watchStream(
      "request-1",
      () => {},
      () => ends.push("ended"),
    );
    await vi.advanceTimersByTimeAsync(0);
    expect(ends).toEqual(["ended"]);
    expect(hub.subscriptions).toHaveLength(0);

    await vi.advanceTimersByTimeAsync(999);
    expect(hub.subscriptions).toHaveLength(0);
    await vi.advanceTimersByTimeAsync(1);
    expect(hub.subscriptions.map((subscription) => subscription.method).sort()).toEqual([
      "WatchBlotter",
      "WatchStream",
    ]);
  });

  it("stops following a stream the trader no longer watches, even when it failed just before", async () => {
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    const ends: string[] = [];
    const client = signalRQuoteRequestClient();
    const stopWatching = client.watchStream(
      "request-1",
      () => {},
      () => ends.push("ended"),
    );
    await vi.waitFor(() => expect(hub.subscriptions).toHaveLength(1));

    hub.subscriptions[0]?.observer.error(new Error("connection lost"));
    stopWatching();
    await vi.advanceTimersByTimeAsync(5_000);

    expect(ends).toEqual(["ended"]);
    expect(hub.subscriptions).toHaveLength(1);
    expect(hub.subscriptions[0]?.disposed).toBe(true);
  });

  it("does not subscribe a watch stopped before its connection opened", async () => {
    const client = signalRQuoteRequestClient();

    client.watchStream(
      "request-1",
      () => {},
      () => {},
    )();
    await settled();

    expect(hub.subscriptions).toHaveLength(0);
  });

  it("tells the watcher when the stream ends", async () => {
    const ends: string[] = [];
    const client = signalRQuoteRequestClient();
    client.watchStream(
      "request-1",
      () => {},
      () => ends.push("ended"),
    );
    await vi.waitFor(() => expect(hub.subscriptions).toHaveLength(1));

    hub.subscriptions[0]?.observer.complete();

    expect(ends).toEqual(["ended"]);
  });
});
