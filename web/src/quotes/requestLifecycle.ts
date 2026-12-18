import type { QuoteStreamMessage } from "./quoteStreams";

export type LifecycleStepName = "requested" | "priced" | "traded" | "expired" | "cancelled" | "rejected";

export type LifecycleStep = { name: LifecycleStepName; state: "done" | "current" | "pending"; at: number | null };

const endingOf = {
  Accepted: { name: "traded", decision: "Traded" },
  Expired: { name: "expired", decision: "Expired" },
  Cancelled: { name: "cancelled", decision: "Cancelled" },
  Rejected: { name: "rejected", decision: "Rejected" },
} as const;

const timeOf = (stream: QuoteStreamMessage, kind: string) =>
  stream.Decisions.find((decision) => decision.Kind === kind)?.AtUnixMilliseconds ?? null;

export function lifecycleOf(stream: QuoteStreamMessage): LifecycleStep[] {
  const requested: LifecycleStep = { name: "requested", state: "done", at: timeOf(stream, "Requested") };
  const isPriced = stream.Bid !== null || stream.Ask !== null;
  if (stream.Status === "Streaming" || stream.Status === "Pulled") {
    return [
      requested,
      { name: "priced", state: isPriced && stream.Status === "Streaming" ? "current" : "pending", at: null },
      { name: "traded", state: "pending", at: null },
    ];
  }
  const ending = endingOf[stream.Status];
  const wasPriced = isPriced || stream.Status === "Accepted";
  return [
    requested,
    ...(wasPriced ? [{ name: "priced" as const, state: "done" as const, at: null }] : []),
    { name: ending.name, state: "done", at: timeOf(stream, ending.decision) },
  ];
}
