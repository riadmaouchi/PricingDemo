import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useEffect } from "react";
import { toast } from "sonner";
import { useClientNotifications } from "./ClientNotifications";
import { type PriceAlert, priceAlertsReachedBy, watchedByPriceAlerts } from "./priceAlerts";
import { describeSpotHistory, useSpotHistory } from "./spotHistory";
import { usePriceAlerts } from "./usePriceAlerts";

const priceReadingInMilliseconds = 10_000;

type ReadSpotHistory = typeof describeSpotHistory;

function WatchedPrice({
  underlyingSymbol,
  alerts,
  onReached,
  readSpotHistory,
}: Readonly<{
  underlyingSymbol: string;
  alerts: readonly PriceAlert[];
  onReached: (reached: readonly PriceAlert[]) => void;
  readSpotHistory: ReadSpotHistory;
}>) {
  const spot = useSpotHistory(underlyingSymbol, readSpotHistory, priceReadingInMilliseconds).data?.Spot ?? null;
  useEffect(() => {
    const reached = priceAlertsReachedBy(alerts, underlyingSymbol, spot);
    if (reached.length > 0) {
      onReached(reached);
    }
  }, [alerts, underlyingSymbol, spot, onReached]);
  return null;
}

export function PriceAlertWatch({
  readSpotHistory = describeSpotHistory,
}: Readonly<{ readSpotHistory?: ReadSpotHistory }>) {
  const clock = useDeskClock();
  const centre = useClientNotifications();
  const { alerts, changeAlerts } = usePriceAlerts();
  const tell = (reached: readonly PriceAlert[]) => {
    const now = clock.now();
    const ids = new Set(reached.map((alert) => alert.id));
    changeAlerts((current) => current.map((alert) => (ids.has(alert.id) ? { ...alert, reachedAt: now } : alert)));
    for (const { id, underlyingSymbol, direction, level } of reached) {
      const told = centre?.tell({
        id: `price:${id}`,
        kind: "priceReached",
        underlyingSymbol,
        direction,
        level,
        atUnixMilliseconds: now,
        isRead: false,
      });
      if (told) {
        toast(told);
      }
    }
  };
  return watchedByPriceAlerts(alerts).map((underlyingSymbol) => (
    <WatchedPrice
      key={underlyingSymbol}
      underlyingSymbol={underlyingSymbol}
      alerts={alerts}
      onReached={tell}
      readSpotHistory={readSpotHistory}
    />
  ));
}
