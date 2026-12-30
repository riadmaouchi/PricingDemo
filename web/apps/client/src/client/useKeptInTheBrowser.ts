import { useCallback, useEffect, useState } from "react";

export function useKeptInTheBrowser<Kept>(storageKey: string, read: (stored: string | null) => Kept) {
  const stored = useCallback(() => {
    try {
      return read(window.localStorage.getItem(storageKey));
    } catch {
      return read(null);
    }
  }, [storageKey, read]);
  const [kept, setKept] = useState(stored);
  useEffect(() => {
    const followTheOtherReaders = (event: StorageEvent) => {
      if (event.key === storageKey) {
        setKept(read(event.newValue));
      }
    };
    window.addEventListener("storage", followTheOtherReaders);
    return () => window.removeEventListener("storage", followTheOtherReaders);
  }, [storageKey, read]);
  const change = useCallback(
    (changed: (current: Kept) => Kept) => {
      const written = JSON.stringify(changed(stored()));
      try {
        window.localStorage.setItem(storageKey, written);
      } catch {
        return;
      }
      window.dispatchEvent(new StorageEvent("storage", { key: storageKey, newValue: written }));
    },
    [storageKey, stored],
  );
  return [kept, change] as const;
}
