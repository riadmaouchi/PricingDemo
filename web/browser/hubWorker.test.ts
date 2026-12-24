import { deskHubConnection, sharedWorkerHub, workerReaches } from "@pricing/desk-kit/realtime/deskHubConnection";
import { optionChainHubPath } from "@pricing/desk-kit/realtime/hubPaths";

function workerOfThisBrowser() {
  const hub = sharedWorkerHub({ SharedWorker, navigator: { userAgentData: {} } }, false);
  if (hub === null) {
    throw new Error("this browser has no shared worker");
  }
  return hub;
}

const neverItsOwnConnection = () => Promise.reject(new Error("the tab opened its own connection"));

describe("the shared hub worker in a real browser", () => {
  it("starts, says it is ready and reaches the hub of the desk", async () => {
    const worker = workerOfThisBrowser();

    expect(await worker.ready).toBe(true);
    expect(await workerReaches(worker.port, optionChainHubPath)).toBe(true);
    expect(await workerReaches(worker.port, "/hubs/unknown")).toBe(false);
  });

  it("carries the stream and the answers of the hub to the tab", async () => {
    const shared = deskHubConnection(optionChainHubPath, neverItsOwnConnection, workerOfThisBrowser());
    const connection = await shared.connected();

    const received = await new Promise<unknown[]>((resolve, reject) => {
      const values: unknown[] = [];
      connection.stream("WatchOptionChain", "BTC", "2026-12-25").subscribe({
        next: (value) => values.push(value),
        complete: () => resolve(values),
        error: reject,
      });
    });

    expect(received).toEqual(["BTC", "2026-12-25"]);
    expect(await connection.invoke("DescribeChain")).toBe("DescribeChain");
  });
});
