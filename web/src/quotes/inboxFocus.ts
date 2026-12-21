import { useSyncExternalStore } from "react";

export type InboxFocus = { requestId: string } | null;

let focus: InboxFocus = null;
const listeners = new Set<() => void>();

function subscribe(onChange: () => void): () => void {
  listeners.add(onChange);
  return () => listeners.delete(onChange);
}

function changeFocus(next: InboxFocus): void {
  focus = next;
  for (const listener of listeners) {
    listener();
  }
}

export function focusRequest(requestId: string): void {
  changeFocus({ requestId });
}

export function forgetInboxFocus(): void {
  if (focus !== null) {
    changeFocus(null);
  }
}

export function useInboxFocus(): InboxFocus {
  return useSyncExternalStore(
    subscribe,
    () => focus,
    () => null,
  );
}
