import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useQuery } from "@tanstack/react-query";
import { CalendarClockIcon, CloudOffIcon, MegaphoneIcon } from "lucide-react";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { economicCalendarQuery, eventsAheadOf, type VenueAnnouncement, venueNewsQueryOf } from "./marketNews";
import "./MarketNewsView.css";

addCockpitViewMessages();

const clockRefreshInMilliseconds = 30_000;

function EconomicEvents({ now }: Readonly<{ now: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const titleId = useId();
  const calendar = useQuery(economicCalendarQuery);
  const events = eventsAheadOf(calendar.data, now);
  const unavailableKinds = calendar.data?.unavailableKinds ?? [];
  return (
    <section className="market-news-section" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("news.calendar.title")}</h3>
      {unavailableKinds.length > 0 && (
        <p className="market-news-missing" role="status">
          {t("news.calendar.notFollowed", {
            kinds: unavailableKinds.map((kind) => t(`economicEvents.${kind}`)).join(", "),
          })}
        </p>
      )}
      {calendar.isPending && <LoadingState label={t("news.calendar.loading")} />}
      {calendar.isError && !calendar.data && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("news.calendar.unavailable")}
          hint={t("news.unavailableHint")}
        />
      )}
      {calendar.data && events.length === 0 && (
        <EmptyState
          icon={<CalendarClockIcon size={18} />}
          title={t("news.calendar.empty")}
          hint={t("news.calendar.emptyHint")}
        />
      )}
      {events.length > 0 && (
        <Table className="desk-table text-xs" aria-labelledby={titleId}>
          <TableHeader>
            <TableRow>
              <TableHead>{t("news.calendar.event")}</TableHead>
              <TableHead>{t("news.calendar.at")}</TableHead>
              <TableHead>{t("news.calendar.in")}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {events.map((event) => {
              const at = Date.parse(event.scheduledAt);
              return (
                <TableRow key={`${event.kind}-${event.scheduledAt}`}>
                  <TableCell>{t(`economicEvents.${event.kind}`)}</TableCell>
                  <TableCell>
                    <time dateTime={event.scheduledAt}>{formatters.appointment.format(at)}</time>
                  </TableCell>
                  <TableCell>{relativeTimeOf(at, now, formatters.relativeTime)}</TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}
      <p className="market-news-notice">{t("news.fredNotice")}</p>
    </section>
  );
}

function AnnouncementTitle({ announcement }: Readonly<{ announcement: VenueAnnouncement }>) {
  return announcement.link ? (
    <a href={announcement.link} target="_blank" rel="noopener noreferrer" className="market-news-link">
      {announcement.title}
    </a>
  ) : (
    announcement.title
  );
}

function VenueAnnouncements({ now, underlyingSymbol }: Readonly<{ now: number; underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const titleId = useId();
  const [isOnlyUnderlying, setIsOnlyUnderlying] = useState(true);
  const news = useQuery(venueNewsQueryOf(isOnlyUnderlying ? underlyingSymbol : null));
  const announcements = news.data?.announcements ?? [];
  const unavailableVenues = news.data?.unavailableVenues ?? [];
  return (
    <section className="market-news-section" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("news.venues.title")}</h3>
      <label className="market-news-filter">
        <input
          type="checkbox"
          checked={isOnlyUnderlying}
          onChange={(event) => setIsOnlyUnderlying(event.target.checked)}
        />
        {t("news.venues.onlyUnderlying", { underlying: underlyingSymbol })}
      </label>
      {unavailableVenues.length > 0 && (
        <p className="market-news-missing" role="status">
          {t("news.venues.notFollowed", { venues: unavailableVenues.join(", ") })}
        </p>
      )}
      {news.isPending && <LoadingState label={t("news.venues.loading")} />}
      {news.isError && !news.data && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("news.venues.unavailable")}
          hint={t("news.unavailableHint")}
        />
      )}
      {news.data && announcements.length === 0 && (
        <EmptyState
          icon={<MegaphoneIcon size={18} />}
          title={t("news.venues.empty")}
          hint={t("news.venues.emptyHint")}
        />
      )}
      {announcements.length > 0 && (
        <Table className="desk-table text-xs" aria-labelledby={titleId}>
          <TableHeader>
            <TableRow>
              <TableHead>{t("news.venues.venue")}</TableHead>
              <TableHead>{t("news.venues.kind")}</TableHead>
              <TableHead>{t("news.venues.announcement")}</TableHead>
              <TableHead>{t("news.venues.published")}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {announcements.map((announcement) => {
              const at = Date.parse(announcement.publishedAt);
              return (
                <TableRow key={`${announcement.venue}-${announcement.publishedAt}-${announcement.title}`}>
                  <TableCell>{announcement.venue}</TableCell>
                  <TableCell>{t(`news.venues.kinds.${announcement.kind}`)}</TableCell>
                  <TableCell className="market-news-title">
                    <AnnouncementTitle announcement={announcement} />
                  </TableCell>
                  <TableCell>
                    <time dateTime={announcement.publishedAt} title={formatters.appointment.format(at)}>
                      {relativeTimeOf(at, now, formatters.relativeTime)}
                    </time>
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}
    </section>
  );
}

export function MarketNewsView({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const now = useNow(clockRefreshInMilliseconds);
  return (
    <section className="market-news" aria-label={t("news.title")}>
      <h2 className="panel-title">{t("news.title")}</h2>
      <EconomicEvents now={now} />
      <VenueAnnouncements now={now} underlyingSymbol={underlyingSymbol} />
    </section>
  );
}
