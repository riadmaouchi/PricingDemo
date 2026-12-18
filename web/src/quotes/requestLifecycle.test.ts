import type { QuoteDecisionMessage } from "./quoteStreams";
import { quoteStream } from "./quoteStreams.testkit";
import { lifecycleOf } from "./requestLifecycle";

const decisions: QuoteDecisionMessage[] = [
  { AtUnixMilliseconds: 1_000, DecidedBy: "client-1", Kind: "Requested", Detail: "" },
  { AtUnixMilliseconds: 5_000, DecidedBy: "client-1", Kind: "Traded", Detail: "" },
  { AtUnixMilliseconds: 9_000, DecidedBy: "trader", Kind: "Rejected", Detail: "" },
];

describe("request lifecycle", () => {
  it("shows a live price as the current step, with the trade still ahead", () => {
    expect(lifecycleOf(quoteStream({ Status: "Streaming", Decisions: decisions }))).toEqual([
      { name: "requested", state: "done", at: 1_000 },
      { name: "priced", state: "current", at: null },
      { name: "traded", state: "pending", at: null },
    ]);
  });

  it("waits for a price while none is shown or the desk pulled it", () => {
    expect(lifecycleOf(quoteStream({ Status: "Streaming", Bid: null, Ask: null }))[1]?.state).toBe("pending");
    expect(lifecycleOf(quoteStream({ Status: "Pulled" }))[1]?.state).toBe("pending");
  });

  it("ends on the trade with its time, or on how the request ended", () => {
    expect(lifecycleOf(quoteStream({ Status: "Accepted", Bid: null, Ask: null, Decisions: decisions }))).toEqual([
      { name: "requested", state: "done", at: 1_000 },
      { name: "priced", state: "done", at: null },
      { name: "traded", state: "done", at: 5_000 },
    ]);
    expect(lifecycleOf(quoteStream({ Status: "Rejected", Bid: null, Ask: null, Decisions: decisions }))).toEqual([
      { name: "requested", state: "done", at: 1_000 },
      { name: "rejected", state: "done", at: 9_000 },
    ]);
    expect(lifecycleOf(quoteStream({ Status: "Expired" })).map((step) => step.name)).toEqual([
      "requested",
      "priced",
      "expired",
    ]);
    expect(lifecycleOf(quoteStream({ Status: "Cancelled" })).at(-1)).toEqual({
      name: "cancelled",
      state: "done",
      at: null,
    });
  });
});
