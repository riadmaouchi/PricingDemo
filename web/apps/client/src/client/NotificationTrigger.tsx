import { BellIcon } from "lucide-react";
import type { ComponentPropsWithRef } from "react";
import { useTranslation } from "react-i18next";
import "./NotificationCentre.css";

type NotificationTriggerProps = ComponentPropsWithRef<"button"> & { unread: number };

export function NotificationTrigger({ unread, ...button }: Readonly<NotificationTriggerProps>) {
  const { t } = useTranslation();
  const label =
    unread > 0 ? t("client.notifications.openWithUnread", { count: unread }) : t("client.notifications.open");
  return (
    <button type="button" className="notification-trigger" aria-label={label} {...button}>
      <BellIcon aria-hidden="true" size={16} />
      {unread > 0 && <span className="notification-count">{unread}</span>}
    </button>
  );
}
