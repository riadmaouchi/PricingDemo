import { useSyncExternalStore } from "react";

const narrowScreen = "(max-width: 640px)";

function narrowScreenQuery(): MediaQueryList | null {
  return typeof window !== "undefined" && typeof window.matchMedia === "function"
    ? window.matchMedia(narrowScreen)
    : null;
}

function subscribe(onChange: () => void): () => void {
  const query = narrowScreenQuery();
  query?.addEventListener("change", onChange);
  return () => query?.removeEventListener("change", onChange);
}

export function useNarrowScreen(): boolean {
  return useSyncExternalStore(
    subscribe,
    () => narrowScreenQuery()?.matches ?? false,
    () => false,
  );
}
