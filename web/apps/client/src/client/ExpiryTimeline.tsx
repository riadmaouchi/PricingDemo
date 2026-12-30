import { addPortfolioMessages } from "../i18n/portfolioMessages";
import "./ExpiryTimeline.css";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import type { ExpiryStop } from "./expiryStops";

addPortfolioMessages();

export function ExpiryTimeline({ stops }: Readonly<{ stops: readonly ExpiryStop[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (stops.length === 0) {
    return null;
  }
  return (
    <ol className="expiry-timeline" aria-label={t("client.portfolio.timeline")}>
      {stops.map((stop) => (
        <li key={stop.expiryDate} className="expiry-timeline-stop">
          <span className="expiry-timeline-date">
            {formatters.expiry.format(new Date(`${stop.expiryDate}T00:00:00Z`))}
          </span>
          <span className="expiry-timeline-left">{formatters.relativeTime.format(stop.daysLeft, "day")}</span>
          <span className="expiry-timeline-detail">
            {t("client.portfolio.timelinePositions", { count: stop.positions })} ·{" "}
            {stop.value === null ? "—" : formatters.price.format(stop.value)}
          </span>
        </li>
      ))}
    </ol>
  );
}
