import { type TraderAlertPreferences, traderAlertStorageKey } from "./traderAlerts";

export function storedTraderAlerts(): string | null {
  try {
    return window.localStorage.getItem(traderAlertStorageKey);
  } catch {
    return null;
  }
}

export function storeTraderAlerts(preferences: TraderAlertPreferences) {
  try {
    window.localStorage.setItem(traderAlertStorageKey, JSON.stringify(preferences));
  } catch {
    return;
  }
}
