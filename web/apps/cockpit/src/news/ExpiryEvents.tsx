import { expiryCutoffOf } from "@pricing/desk-kit/chains/expiryCalendar";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { economicCalendarQuery } from "./marketNews";

addCockpitViewMessages();

export type NoteOfExpiry = (expiryDate: string, tradingExpiries: readonly string[]) => string | undefined;

export function ExpiryEvents({ children }: Readonly<{ children: (noteOf: NoteOfExpiry) => ReactNode }>) {
  const { t } = useTranslation();
  const calendar = useQuery(economicCalendarQuery);
  const events = calendar.data?.events ?? [];
  return children(
    (expiryDate, tradingExpiries) =>
      events
        .filter((event) => {
          const at = Date.parse(event.scheduledAt);
          return tradingExpiries.find((trading) => at < expiryCutoffOf(trading)) === expiryDate;
        })
        .map((event) => t(`economicEvents.${event.kind}`))
        .join(" · ") || undefined,
  );
}
