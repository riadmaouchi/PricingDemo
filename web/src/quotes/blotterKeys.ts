import type { QuoteStreamMessage } from "./quoteStreams";

export type BlotterKeyAction = "next" | "previous" | "pullOrResume";

const actions: Record<string, BlotterKeyAction> = {
  j: "next",
  ArrowDown: "next",
  k: "previous",
  ArrowUp: "previous",
  x: "pullOrResume",
};

export function blotterKeyActionOf(
  key: string,
  modifiers: { ctrlKey: boolean; metaKey: boolean; altKey: boolean },
  isTyping: boolean,
): BlotterKeyAction | null {
  if (isTyping || modifiers.ctrlKey || modifiers.metaKey || modifiers.altKey) {
    return null;
  }
  return actions[key] ?? null;
}

export function neighbourOf(
  shown: readonly QuoteStreamMessage[],
  selectedId: string | null,
  step: 1 | -1,
): string | null {
  if (shown.length === 0) {
    return null;
  }
  const index = shown.findIndex((stream) => stream.RequestId === selectedId);
  if (index < 0) {
    return shown[0]?.RequestId ?? null;
  }
  return shown[Math.min(shown.length - 1, Math.max(0, index + step))]?.RequestId ?? null;
}

export function isTypingIn(target: EventTarget | null): boolean {
  return (
    target instanceof HTMLElement &&
    (target.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName))
  );
}
