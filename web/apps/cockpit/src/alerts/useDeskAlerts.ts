import { marketDataProviders } from "@pricing/desk-kit/desk/providerCatalog";
import { describeVenues } from "@pricing/desk-kit/desk/venueHealth";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { type DeskQuotingMessage, isOpen, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf, timeLeftInSeconds } from "@pricing/desk-kit/quotes/requestInbox";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useQueries, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { economicCalendarQuery } from "../news/marketNews";
import { type LimitUsage, limitKeyOf, limitNamesOf, limitUsagesOf } from "../quotes/limitUsage";
import { describeStablecoinPegs, quotedPegsOf } from "../quotes/pegStatus";
import { expiringRequestsOf } from "../quotes/traderAlerts";
import type { PersonalAlert } from "./alertRules";
import {
  type AlertSource,
  byUrgency,
  type DeskAlert,
  eventsAbout,
  silentVenuesOf,
  underlyingsWithoutAPrice,
  type VenueReading,
} from "./alertUrgency";
import { useAlertText } from "./useAlertText";

const readingsRefreshInMilliseconds = 5_000;
const reachedAlertKeptForMilliseconds = 3_600_000;
const noneAnnounced: ReadonlySet<string> = new Set();

const venueNameOf = (venue: string) => marketDataProviders.find((provider) => provider.id === venue)?.name ?? venue;

export type AlertReaders = {
  readVenueHealth?: typeof describeVenues;
  readPegs?: typeof describeStablecoinPegs;
};

function useOpenRequests() {
  const client = useDeskQuoteRequests();
  const [streams, setStreams] = useState<readonly QuoteStreamMessage[]>([]);
  useEffect(() => client.watchBlotter(setStreams), [client]);
  return streams.filter(isOpen);
}

function useVenueReadings(underlyings: readonly string[], readVenueHealth: typeof describeVenues) {
  return useQueries({
    queries: underlyings.map((underlyingSymbol) => ({
      queryKey: ["venue-health", underlyingSymbol],
      queryFn: () => readVenueHealth(underlyingSymbol),
      refetchInterval: readingsRefreshInMilliseconds,
    })),
    combine: (results) => ({
      isEveryoneRead: results.every((result) => result.data !== undefined),
      readings: results.flatMap(({ data }, position): VenueReading[] =>
        data === undefined ? [] : [{ underlyingSymbol: underlyings[position] ?? "", health: data }],
      ),
    }),
  });
}

function useAlertTexts() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const personalText = useAlertText();
  return {
    ofLimit: (usage: LimitUsage): DeskAlert => ({
      key: `limit-${limitKeyOf(usage)}`,
      source: "limits",
      severity: usage.level === "beyond" ? "urgent" : "watch",
      text: t(usage.level === "beyond" ? "riskStrip.limitBeyond" : "riskStrip.limitClose", {
        limit: t(`riskStrip.${usage.label}`, limitNamesOf(usage, formatters.expiry)),
      }),
      action: t(usage.label === "delta" ? "deskAlerts.hedge" : "deskAlerts.seeTheRisk"),
      href: usage.label === "delta" ? "/station" : "/positions",
    }),
    ofPeg: (peg: ReturnType<typeof quotedPegsOf>[number]): DeskAlert => ({
      key: `peg-${peg.Token}`,
      source: "pegs",
      severity: peg.Status === "Lost" ? "urgent" : "watch",
      text: t(peg.Status === "Lost" ? "stablecoinPegs.lostAlert" : "stablecoinPegs.strainedAlert", {
        token: peg.Token,
        deviation: formatters.percentChange.format(peg.Deviation ?? 0),
        currency: peg.ReferenceCurrency,
      }),
      action: t("deskAlerts.seeTheSources"),
      href: "/markets",
    }),
    ofMissingPrice: (underlying: string): DeskAlert => ({
      key: `price-${underlying}`,
      source: "prices",
      severity: "urgent",
      text: t("deskAlerts.noFreshPrice", { underlying }),
      action: t("deskAlerts.seeTheSources"),
      href: "/markets",
    }),
    ofSilentVenue: ({ venue, underlyings }: { venue: string; underlyings: readonly string[] }): DeskAlert => ({
      key: `venue-${venue}`,
      source: "prices",
      severity: "watch",
      text: t("deskAlerts.silentVenue", {
        venue: venueNameOf(venue),
        underlyings: underlyings.join(", "),
      }),
      action: t("deskAlerts.seeTheSources"),
      href: "/markets",
    }),
    ofEvent: ({ event, at, severity }: ReturnType<typeof eventsAbout>[number], now: number): DeskAlert => ({
      key: `event-${event.kind}-${event.scheduledAt}`,
      source: "events",
      severity,
      text: t("deskAlerts.event", {
        event: t(`economicEvents.${event.kind}`),
        when: relativeTimeOf(at, now, formatters.relativeTime),
      }),
      action: t("deskAlerts.seeTheCalendar"),
      href: "/news",
    }),
    ofRequest: (stream: QuoteStreamMessage, now: number): DeskAlert => ({
      key: `request-${stream.RequestId}`,
      source: "requests",
      severity: "urgent",
      text: t("blotter.expiringSoon", {
        client: clientLabelOf(stream),
        option: optionNameOf(
          {
            underlyingSymbol: stream.UnderlyingSymbol,
            expiryDate: stream.ExpiryDate,
            strike: Number(stream.Strike),
            right: stream.Right,
          },
          formatters,
        ),
        seconds: timeLeftInSeconds(stream, now),
      }),
      action: t("deskAlerts.answer"),
      href: "/requests",
      requestId: stream.RequestId,
    }),
    ofPersonal: (alert: PersonalAlert): DeskAlert => ({
      key: `personal-${alert.id}`,
      source: "personal",
      severity: "watch",
      text: personalText(alert),
      action: t(alert.underlyingSymbol === null ? "deskAlerts.seeTheRisk" : "deskAlerts.seeTheChain"),
      href: alert.underlyingSymbol === null ? "/positions" : `/chain/${encodeURIComponent(alert.underlyingSymbol)}`,
    }),
  };
}

export function useDeskAlerts(
  desk: DeskQuotingMessage,
  personalAlerts: readonly PersonalAlert[],
  { readVenueHealth = describeVenues, readPegs = describeStablecoinPegs }: AlertReaders,
): { alerts: DeskAlert[]; sourcesRead: AlertSource[] } {
  const texts = useAlertTexts();
  const now = useNow(1_000);
  const requests = useOpenRequests();
  const underlyings = [
    ...new Set([
      ...desk.Exposure.map((exposure) => exposure.UnderlyingSymbol),
      ...requests.map((stream) => stream.UnderlyingSymbol),
    ]),
  ].toSorted((left, right) => left.localeCompare(right));
  const venues = useVenueReadings(underlyings, readVenueHealth);
  const pegs = useQuery({
    queryKey: ["stablecoin-pegs"],
    queryFn: readPegs,
    refetchInterval: readingsRefreshInMilliseconds,
  }).data;
  const calendar = useQuery(economicCalendarQuery).data;
  const alerts = byUrgency([
    ...expiringRequestsOf(requests, now, noneAnnounced).map((stream) => texts.ofRequest(stream, now)),
    ...limitUsagesOf(desk)
      .filter((usage) => usage.level !== "comfortable")
      .map(texts.ofLimit),
    ...underlyingsWithoutAPrice(venues.readings, now).map(texts.ofMissingPrice),
    ...quotedPegsOf(pegs ?? [])
      .filter((peg) => peg.Status !== "Held")
      .map(texts.ofPeg),
    ...silentVenuesOf(venues.readings, now).map(texts.ofSilentVenue),
    ...personalAlerts
      .filter((alert) => alert.reachedAt !== null && now - alert.reachedAt < reachedAlertKeptForMilliseconds)
      .map(texts.ofPersonal),
    ...eventsAbout(calendar?.events ?? [], now).map((about) => texts.ofEvent(about, now)),
  ]);
  const sourcesRead: AlertSource[] = [
    "limits",
    ...(pegs ? (["pegs"] as const) : []),
    ...(venues.isEveryoneRead ? (["prices"] as const) : []),
    ...(calendar ? (["events"] as const) : []),
  ];
  return { alerts, sourcesRead };
}
