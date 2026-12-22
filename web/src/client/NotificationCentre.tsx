import { lazy, Suspense, useState } from "react";
import { useClientNotifications } from "./ClientNotifications";
import type { NotificationCentreProps } from "./NotificationCentrePopover";
import { NotificationTrigger } from "./NotificationTrigger";

const loadNotificationCentre = () => import("./NotificationCentrePopover");
const NotificationCentrePopover = lazy(() =>
  loadNotificationCentre().then((module) => ({ default: module.NotificationCentrePopover })),
);

export function NotificationCentre({ onShowChain }: Readonly<NotificationCentreProps>) {
  const centre = useClientNotifications();
  const [isWanted, setIsWanted] = useState(false);
  if (centre === null) {
    return null;
  }
  if (!isWanted) {
    return (
      <NotificationTrigger
        unread={centre.unread}
        onClick={() => setIsWanted(true)}
        onPointerEnter={() => void loadNotificationCentre()}
        onFocus={() => void loadNotificationCentre()}
      />
    );
  }
  return (
    <Suspense fallback={<NotificationTrigger unread={centre.unread} />}>
      <NotificationCentrePopover onShowChain={onShowChain} />
    </Suspense>
  );
}
