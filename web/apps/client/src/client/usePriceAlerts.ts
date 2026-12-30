import { useCallback, useEffect, useState } from "react";
import { type PriceAlert, priceAlertsStorageKey, readPriceAlerts } from "./priceAlerts";

function storedAlerts(): PriceAlert[] {
  try {
    return readPriceAlerts(window.localStorage.getItem(priceAlertsStorageKey));
  } catch {
    return [];
  }
}

export function usePriceAlerts() {
  const [alerts, setAlerts] = useState(storedAlerts);
  useEffect(() => {
    const followTheOtherLists = (event: StorageEvent) => {
      if (event.key === priceAlertsStorageKey) {
        setAlerts(readPriceAlerts(event.newValue));
      }
    };
    window.addEventListener("storage", followTheOtherLists);
    return () => window.removeEventListener("storage", followTheOtherLists);
  }, []);
  const changeAlerts = useCallback((change: (current: readonly PriceAlert[]) => PriceAlert[]) => {
    const next = change(storedAlerts());
    const written = JSON.stringify(next);
    try {
      window.localStorage.setItem(priceAlertsStorageKey, written);
    } catch {
      return;
    }
    window.dispatchEvent(new StorageEvent("storage", { key: priceAlertsStorageKey, newValue: written }));
  }, []);
  return { alerts, changeAlerts };
}
