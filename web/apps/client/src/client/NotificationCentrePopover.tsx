import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { useClientNotifications } from "./ClientNotifications";
import { NotificationTrigger } from "./NotificationTrigger";
import type { ClientNotification } from "./requestNotifications";

export type NotificationCentreProps = {
  onShowChain: (chain: ChainSelection) => void;
};

export function NotificationCentrePopover({ onShowChain }: Readonly<NotificationCentreProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const centre = useClientNotifications();
  const { open } = useQuoteTickets();
  const [isOpen, setIsOpen] = useState(true);
  if (centre === null) {
    return null;
  }
  const { notifications, unread, textOf, markRead, markAllRead, browserAlerts } = centre;
  const openNotification = (notification: ClientNotification) => {
    markRead(notification.id);
    setIsOpen(false);
    if (notification.kind === "priceReached") {
      onShowChain({ underlyingSymbol: notification.underlyingSymbol, expiryDate: "" });
      return;
    }
    open(notification.option);
    onShowChain({ underlyingSymbol: notification.option.underlyingSymbol, expiryDate: notification.option.expiryDate });
  };
  return (
    <Popover open={isOpen} onOpenChange={setIsOpen}>
      <PopoverTrigger asChild>
        <NotificationTrigger unread={unread} />
      </PopoverTrigger>
      <PopoverContent align="end" className="notification-centre">
        <div className="notification-centre-header">
          <h2 className="notification-centre-title">{t("client.notifications.title")}</h2>
          {unread > 0 && (
            <button type="button" className="notification-centre-action" onClick={markAllRead}>
              {t("client.notifications.markAllRead")}
            </button>
          )}
        </div>
        {notifications.length === 0 ? (
          <p className="notification-centre-empty">{t("client.notifications.empty")}</p>
        ) : (
          <ul className="notification-list" aria-label={t("client.notifications.title")}>
            {notifications.map((notification) => (
              <li key={notification.id}>
                <button
                  type="button"
                  className="notification-item"
                  data-read={notification.isRead}
                  data-kind={notification.kind}
                  onClick={() => openNotification(notification)}
                >
                  <span data-testid="notification-text">{textOf(notification)}</span>
                  <time
                    className="notification-time"
                    dateTime={new Date(notification.atUnixMilliseconds).toISOString()}
                  >
                    {formatters.time.format(notification.atUnixMilliseconds)}
                  </time>
                </button>
              </li>
            ))}
          </ul>
        )}
        <BrowserAlertsChoice {...browserAlerts} />
      </PopoverContent>
    </Popover>
  );
}

type BrowserAlertsChoiceProps = {
  permission: string;
  isOn: boolean;
  turnOn: () => void;
  turnOff: () => void;
};

function BrowserAlertsChoice({ permission, isOn, turnOn, turnOff }: Readonly<BrowserAlertsChoiceProps>) {
  const { t } = useTranslation();
  if (permission === "unsupported") {
    return null;
  }
  if (permission === "denied") {
    return <p className="notification-centre-hint">{t("client.notifications.browserBlocked")}</p>;
  }
  if (isOn) {
    return (
      <button type="button" className="notification-centre-action" onClick={turnOff}>
        {t("client.notifications.browserOff")}
      </button>
    );
  }
  return (
    <button type="button" className="notification-centre-action" onClick={turnOn}>
      {t("client.notifications.browserOn")}
    </button>
  );
}
