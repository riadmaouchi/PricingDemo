import { describe, expect, it } from "vitest";
import { clientMarkOutsPath, markOutsOfClient } from "./clientMarkOuts";

describe("mark-out of a client", () => {
  it("asks the request history for the last seven days, including trades settled until tomorrow", () => {
    const now = Date.UTC(2026, 11, 20, 10);

    const path = clientMarkOutsPath(now);

    expect(path).toBe(
      `/api/request-history/mark-outs?settledFrom=${encodeURIComponent("2026-12-13T10:00:00.000Z")}&settledBefore=${encodeURIComponent("2026-12-21T10:00:00.000Z")}`,
    );
  });

  it("keeps the horizons of one client, shortest first", () => {
    const lines = [
      { clientId: "client-1", horizonInMilliseconds: 60_000, trades: 2, deskMarkOut: -40 },
      { clientId: "client-2", horizonInMilliseconds: 1_000, trades: 1, deskMarkOut: 5 },
      { clientId: "client-1", horizonInMilliseconds: 1_000, trades: 2, deskMarkOut: 30 },
      { clientId: "client-1", horizonInMilliseconds: 10_000, trades: 2, deskMarkOut: Number.NaN },
    ];

    expect(markOutsOfClient(lines, "client-1").map((line) => line.horizonInMilliseconds)).toEqual([1_000, 60_000]);
    expect(markOutsOfClient(lines, "client-9")).toEqual([]);
  });
});
