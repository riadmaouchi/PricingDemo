import { adjustedPricing, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";

export type BlotterKeyAction = "next" | "previous" | "pullOrResume" | "skewDown" | "skewUp" | "price" | "reject";

const actions: Record<string, BlotterKeyAction> = {
  j: "next",
  ArrowDown: "next",
  k: "previous",
  ArrowUp: "previous",
  x: "pullOrResume",
  ArrowLeft: "skewDown",
  ArrowRight: "skewUp",
  p: "price",
  r: "reject",
};

export type BlotterKeyEffect =
  { kind: "adjust"; halfSpreadInTicks: number; skewInTicks: number } | { kind: "focus"; field: "price" | "reject" };

export function priceKeyEffectOf(action: BlotterKeyAction, stream: QuoteStreamMessage | null): BlotterKeyEffect | null {
  if (stream === null || (stream.Status !== "Streaming" && stream.Status !== "Pulled")) {
    return null;
  }
  if (action === "price" || action === "reject") {
    return { kind: "focus", field: action };
  }
  if ((action === "skewDown" || action === "skewUp") && stream.Mode === "Automatic") {
    const pricing = adjustedPricing(stream, { skewInTicks: action === "skewUp" ? 1 : -1 });
    return pricing.skewInTicks === stream.SkewInTicks ? null : { kind: "adjust", ...pricing };
  }
  return null;
}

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
