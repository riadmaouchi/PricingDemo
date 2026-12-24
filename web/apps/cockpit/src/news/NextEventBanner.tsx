import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link } from "wouter";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { economicCalendarQuery, eventToAnnounce } from "./marketNews";
import "./NextEventBanner.css";

addCockpitViewMessages();

const imminentInMilliseconds = 3_600_000;

export function NextEventBanner() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const now = useNow(1_000);
  const calendar = useQuery(economicCalendarQuery);
  const event = eventToAnnounce(calendar.data, now);
  if (!event) {
    return null;
  }
  const at = Date.parse(event.scheduledAt);
  return (
    <aside className="next-event" aria-label={t("news.next")} data-imminent={at - now <= imminentInMilliseconds}>
      <strong>{t(`economicEvents.${event.kind}`)}</strong>
      <span>{relativeTimeOf(at, now, formatters.relativeTime)}</span>
      <time dateTime={event.scheduledAt}>{formatters.appointment.format(at)}</time>
      <Link href="/news" className="next-event-link">
        {t("news.open")}
      </Link>
    </aside>
  );
}
