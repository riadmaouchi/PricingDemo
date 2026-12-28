import { useCallback, useEffect, useState } from "react";
import { type PersonalAlert, personalAlertsStorageKey, readPersonalAlerts } from "./alertRules";

function storedAlerts(): PersonalAlert[] {
  try {
    return readPersonalAlerts(window.localStorage.getItem(personalAlertsStorageKey));
  } catch {
    return [];
  }
}

function storeAlerts(alerts: readonly PersonalAlert[]) {
  try {
    window.localStorage.setItem(personalAlertsStorageKey, JSON.stringify(alerts));
  } catch {
    return;
  }
}

export function usePersonalAlerts() {
  const [alerts, setAlerts] = useState(storedAlerts);
  useEffect(() => {
    const followOtherTabs = (event: StorageEvent) => {
      if (event.key === personalAlertsStorageKey) {
        setAlerts(readPersonalAlerts(event.newValue));
      }
    };
    window.addEventListener("storage", followOtherTabs);
    return () => window.removeEventListener("storage", followOtherTabs);
  }, []);
  const changeAlerts = useCallback((change: (current: readonly PersonalAlert[]) => PersonalAlert[]) => {
    const next = change(storedAlerts());
    storeAlerts(next);
    setAlerts(next);
  }, []);
  return { alerts, changeAlerts };
}
