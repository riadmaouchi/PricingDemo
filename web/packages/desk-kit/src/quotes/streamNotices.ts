import { isOpen, type QuoteStreamMessage } from "./quoteStreams";

export type StreamNotice = "priced" | "traded" | "expired" | "cancelled" | "rejected";

const isPriced = (stream: QuoteStreamMessage) =>
  stream.Status === "Streaming" && (stream.Bid !== null || stream.Ask !== null);

const endings: Record<string, StreamNotice> = {
  Accepted: "traded",
  Expired: "expired",
  Cancelled: "cancelled",
  Rejected: "rejected",
};

export function streamNoticeOf(
  previous: QuoteStreamMessage | null,
  current: QuoteStreamMessage | null,
): StreamNotice | null {
  if (current === null || previous === null || previous.RequestId !== current.RequestId) {
    return null;
  }
  if (isOpen(previous) && !isOpen(current)) {
    return endings[current.Status] ?? null;
  }
  return !isPriced(previous) && isPriced(current) ? "priced" : null;
}
