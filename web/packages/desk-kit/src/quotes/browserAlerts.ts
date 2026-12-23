import { useCallback, useState } from "react";

export type BrowserAlertPermission = NotificationPermission | "unsupported";

export type BrowserAlerts = {
  permission: () => BrowserAlertPermission;
  requestPermission: () => Promise<BrowserAlertPermission>;
  show: (title: string, body: string, tag: string) => void;
};

export const notificationAlerts: BrowserAlerts = {
  permission: () => (typeof Notification === "undefined" ? "unsupported" : Notification.permission),
  requestPermission: () =>
    typeof Notification === "undefined" ? Promise.resolve("unsupported") : Notification.requestPermission(),
  show: (title, body, tag) => {
    new Notification(title, { body, tag });
  },
};

export type Arrival = { requestId: string; text: string };

export function alertArrivals(
  arrivals: readonly Arrival[],
  title: string,
  isPageHidden: boolean,
  alerts: BrowserAlerts,
): number {
  if (!isPageHidden || alerts.permission() !== "granted") {
    return 0;
  }
  for (const arrival of arrivals) {
    alerts.show(title, arrival.text, arrival.requestId);
  }
  return arrivals.length;
}

export function useBrowserAlertPermission(alerts: BrowserAlerts) {
  const [permission, setPermission] = useState<BrowserAlertPermission>(() => alerts.permission());
  const enable = useCallback(() => {
    void alerts
      .requestPermission()
      .then(setPermission)
      .catch(() => {});
  }, [alerts]);
  return { permission, enable };
}
