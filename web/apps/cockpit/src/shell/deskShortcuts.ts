import type { DeskView } from "./TopBar";

export const viewShortcutKeys: Record<DeskView, string> = {
  station: "d",
  chain: "c",
  workspaces: "w",
  trades: "t",
  quoteRequests: "r",
  positions: "p",
  review: "b",
  sheets: "s",
  parameters: "v",
  tokens: "k",
  news: "n",
  markets: "m",
  instruments: "i",
  operations: "o",
};

export const chordLeader = "g";
export const chordWindowInMilliseconds = 1_000;

export type ShortcutEvent = {
  key: string;
  metaKey: boolean;
  ctrlKey: boolean;
  altKey: boolean;
  target: EventTarget | null;
};

export type ShortcutCommand = { kind: "view"; view: DeskView } | { kind: "shortcuts" } | { kind: "palette" };

export type ShortcutState = { leaderPressedAt: number | null };

export const noShortcutPending: ShortcutState = { leaderPressedAt: null };

export function viewShortcutOf(view: DeskView): string {
  return `${chordLeader.toUpperCase()} ${viewShortcutKeys[view].toUpperCase()}`;
}

export function isTypingIn(target: EventTarget | null): boolean {
  if (typeof HTMLElement === "undefined" || !(target instanceof HTMLElement)) {
    return false;
  }
  return (
    ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName) ||
    target.closest("[contenteditable]:not([contenteditable='false']), [role='combobox'], [role='textbox']") !== null
  );
}

export function readShortcut(
  state: ShortcutState,
  event: ShortcutEvent,
  at: number,
  availableViews: readonly DeskView[],
): { state: ShortcutState; command: ShortcutCommand | null } {
  if (event.key.toLowerCase() === "k" && (event.metaKey || event.ctrlKey) && !event.altKey) {
    return { state: noShortcutPending, command: { kind: "palette" } };
  }
  if (event.metaKey || event.ctrlKey || event.altKey || isTypingIn(event.target)) {
    return { state: noShortcutPending, command: null };
  }
  if (event.key === "?") {
    return { state: noShortcutPending, command: { kind: "shortcuts" } };
  }
  const key = event.key.toLowerCase();
  const isWithinChord = state.leaderPressedAt !== null && at - state.leaderPressedAt <= chordWindowInMilliseconds;
  if (isWithinChord) {
    const view = availableViews.find((candidate) => viewShortcutKeys[candidate] === key);
    if (view) {
      return { state: noShortcutPending, command: { kind: "view", view } };
    }
  }
  if (key === chordLeader) {
    return { state: { leaderPressedAt: at }, command: null };
  }
  return { state: noShortcutPending, command: null };
}
