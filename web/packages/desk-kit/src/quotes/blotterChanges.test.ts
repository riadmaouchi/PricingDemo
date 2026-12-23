import { describe, expect, it } from "vitest";
import { blotterAfter, blotterFollowing } from "./blotterChanges";
import type { QuoteStreamMessage } from "./quoteStreams";

function view(requestId: string, expiresAt: number, status = "Streaming"): QuoteStreamMessage {
  return { RequestId: requestId, ExpiresAtUnixMilliseconds: expiresAt, Status: status } as QuoteStreamMessage;
}

describe("blotter changes", () => {
  it("rebuilds the blotter from a snapshot, then applies only what changed and what left", () => {
    const received: string[][] = [];
    const follow = blotterFollowing((views) =>
      received.push(views.map((shown) => `${shown.RequestId}:${shown.Status}`)),
    );

    follow({ IsSnapshot: true, Changed: [view("a", 1), view("b", 3), view("c", 2)], Removed: [] });
    follow({ IsSnapshot: false, Changed: [view("a", 1, "Traded")], Removed: ["c"] });
    follow({ IsSnapshot: false, Changed: [view("d", 4)], Removed: ["unknown"] });

    expect(received).toEqual([
      ["b:Streaming", "c:Streaming", "a:Streaming"],
      ["b:Streaming", "a:Traded"],
      ["d:Streaming", "b:Streaming", "a:Traded"],
    ]);
  });

  it("forgets every row a new snapshot no longer holds, as after a reconnection", () => {
    const before = blotterAfter(new Map(), { IsSnapshot: true, Changed: [view("a", 1), view("b", 2)], Removed: [] });

    const after = blotterAfter(before, { IsSnapshot: true, Changed: [view("b", 2, "Pulled")], Removed: [] });

    expect([...after.keys()]).toEqual(["b"]);
    expect(after.get("b")?.Status).toBe("Pulled");
    expect([...before.keys()]).toEqual(["a", "b"]);
  });
});
