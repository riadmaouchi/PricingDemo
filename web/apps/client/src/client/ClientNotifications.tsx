import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import {
  alertArrivals,
  type BrowserAlertPermission,
  type BrowserAlerts,
  notificationAlerts,
} from "@pricing/desk-kit/quotes/browserAlerts";
import { rejectionReasonShown } from "@pricing/desk-kit/quotes/quoteStreams";
import { type QuoteStreamWatcher, QuoteStreamWatcherContext } from "@pricing/desk-kit/quotes/quoteStreamWatcher";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { createContext, type ReactNode, useCallback, useContext, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  allMarkedRead,
  type ClientNotification,
  clientNotificationOf,
  markedRead,
  unreadCountOf,
  withNotification,
} from "./requestNotifications";

type ClientNotificationCentre = {
  notifications: readonly ClientNotification[];
  unread: number;
  textOf: (notification: ClientNotification) => string;
  tell: (notification: ClientNotification) => string;
  markRead: (id: string) => void;
  markAllRead: () => void;
  browserAlerts: {
    permission: BrowserAlertPermission;
    isOn: boolean;
    turnOn: () => void;
    turnOff: () => void;
  };
};

const ClientNotificationsContext = createContext<ClientNotificationCentre | null>(null);

type ClientNotificationsProviderProps = {
  children: ReactNode;
  alerts?: BrowserAlerts;
  isPageHidden?: () => boolean;
};

const pageIsHidden = () => document.visibilityState === "hidden";

export function ClientNotificationsProvider({
  children,
  alerts = notificationAlerts,
  isPageHidden = pageIsHidden,
}: Readonly<ClientNotificationsProviderProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clock = useDeskClock();
  const [notifications, setNotifications] = useState<ClientNotification[]>([]);
  const [permission, setPermission] = useState<BrowserAlertPermission>(() => alerts.permission());
  const [areBrowserAlertsOn, setAreBrowserAlertsOn] = useState(false);
  const textOf = useCallback(
    (notification: ClientNotification) => {
      if (notification.kind === "priceReached") {
        return t(`client.notifications.priceReached.${notification.direction}`, {
          underlying: notification.underlyingSymbol,
          level: formatters.price.format(notification.level),
        });
      }
      const option = optionNameOf(notification.option, formatters);
      if (notification.kind === "rejected" && notification.reason) {
        return t("client.notifications.rejectedBecause", {
          option,
          reason: rejectionReasonShown(notification.reason, t),
        });
      }
      return t(`client.notifications.kinds.${notification.kind}`, { option });
    },
    [t, formatters],
  );
  const tell = useCallback(
    (notification: ClientNotification) => {
      const text = textOf(notification);
      setNotifications((kept) => withNotification(kept, notification));
      if (areBrowserAlertsOn) {
        alertArrivals([{ requestId: notification.id, text }], t("client.notifications.title"), isPageHidden(), alerts);
      }
      return text;
    },
    [areBrowserAlertsOn, textOf, t, isPageHidden, alerts],
  );
  const watcher = useCallback<QuoteStreamWatcher>(
    (previous, current) => {
      const notification = clientNotificationOf(previous, current, clock.now());
      if (notification !== null) {
        tell(notification);
      }
    },
    [clock, tell],
  );
  const markRead = useCallback((id: string) => setNotifications((current) => markedRead(current, id)), []);
  const markAllRead = useCallback(() => setNotifications((current) => allMarkedRead(current)), []);
  const turnOn = useCallback(() => {
    void alerts
      .requestPermission()
      .then((granted) => {
        setPermission(granted);
        setAreBrowserAlertsOn(granted === "granted");
      })
      .catch(() => {});
  }, [alerts]);
  const turnOff = useCallback(() => setAreBrowserAlertsOn(false), []);
  const centre = useMemo<ClientNotificationCentre>(
    () => ({
      notifications,
      unread: unreadCountOf(notifications),
      textOf,
      tell,
      markRead,
      markAllRead,
      browserAlerts: { permission, isOn: areBrowserAlertsOn, turnOn, turnOff },
    }),
    [notifications, textOf, tell, markRead, markAllRead, permission, areBrowserAlertsOn, turnOn, turnOff],
  );
  return (
    <ClientNotificationsContext.Provider value={centre}>
      <QuoteStreamWatcherContext.Provider value={watcher}>{children}</QuoteStreamWatcherContext.Provider>
    </ClientNotificationsContext.Provider>
  );
}

export function useClientNotifications(): ClientNotificationCentre | null {
  return useContext(ClientNotificationsContext);
}
