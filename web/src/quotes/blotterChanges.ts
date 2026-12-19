import type { BlotterChangesMessage, QuoteStreamMessage } from "./quoteStreams";

export function blotterAfter(
  blotter: ReadonlyMap<string, QuoteStreamMessage>,
  changes: BlotterChangesMessage,
): Map<string, QuoteStreamMessage> {
  const next = changes.IsSnapshot ? new Map<string, QuoteStreamMessage>() : new Map(blotter);
  for (const requestId of changes.Removed) {
    next.delete(requestId);
  }
  for (const view of changes.Changed) {
    next.set(view.RequestId, view);
  }
  return next;
}

export function blotterViewsOf(blotter: ReadonlyMap<string, QuoteStreamMessage>): QuoteStreamMessage[] {
  return [...blotter.values()].sort(
    (first, second) => second.ExpiresAtUnixMilliseconds - first.ExpiresAtUnixMilliseconds,
  );
}

export function blotterFollowing(
  onViews: (views: QuoteStreamMessage[]) => void,
): (changes: BlotterChangesMessage) => void {
  let blotter: ReadonlyMap<string, QuoteStreamMessage> = new Map();
  return (changes) => {
    blotter = blotterAfter(blotter, changes);
    onViews(blotterViewsOf(blotter));
  };
}
