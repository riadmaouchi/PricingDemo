import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountOf, isOpen, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf, lifetimeLeftOf, timeLeftInSeconds, urgencyOf } from "@pricing/desk-kit/quotes/requestInbox";
import { InboxIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { ClientStanding } from "../quotes/ClientStanding";
import { InboxAlertSettings } from "../quotes/InboxAlertSettings";
import { KeyHint } from "../quotes/KeyHint";
import { OpenRequestOrderChoice } from "../quotes/OpenRequestOrderChoice";
import { OptionDescription } from "../quotes/OptionDescription";
import { HandlerMark } from "../quotes/RequestHandling";
import { useClientTiers } from "../quotes/useClientTiers";
import type { RequestInbox } from "../quotes/useRequestInbox";
import "./StationRequests.css";

addCockpitViewMessages();

export function StationRequests({
  inbox,
  shownRequestId,
}: Readonly<{ inbox: RequestInbox; shownRequestId: string | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clientTiers = useClientTiers();
  const { streams, now, openStreams, settledToday, settledShown, isSettledExpanded, toggleSettled, select } = inbox;
  const lineOf = (stream: QuoteStreamMessage) => (
    <li key={stream.RequestId}>
      <button
        type="button"
        className={`station-request station-request--${urgencyOf(stream, now)}`}
        data-request-id={stream.RequestId}
        aria-current={shownRequestId === stream.RequestId}
        onClick={() => select(stream)}
      >
        <span className="station-request-client">
          {clientLabelOf(stream)} <ClientStanding clientId={stream.ClientId} streams={streams} tiers={clientTiers} />{" "}
          <HandlerMark stream={stream} desk={inbox.desk} />
        </span>{" "}
        <span className="station-request-time">
          {isOpen(stream)
            ? t("blotter.secondsLeft", { count: timeLeftInSeconds(stream, now) })
            : t(`quotes.status.${stream.Status}`)}
        </span>{" "}
        <span className="station-request-option">
          <OptionDescription stream={stream} />
        </span>{" "}
        <span className="station-request-quantity">
          {t("station.contracts", { quantity: formatters.amount.format(amountOf(stream.Quantity)) })}
        </span>
        {isOpen(stream) && (
          <span className="blotter-countdown" aria-hidden="true">
            <span style={{ inlineSize: `${Math.round(lifetimeLeftOf(stream, now) * 100)}%` }} />
          </span>
        )}
      </button>
    </li>
  );
  return (
    <section className="station-requests" aria-label={t("blotter.title")}>
      <header className="station-requests-header">
        <h2 className="panel-title">
          {t("blotter.openSection", { count: openStreams.length })} {openStreams.length > 1 && <KeyHint keys="J K" />}
        </h2>
        <div className="station-requests-alerts">
          <InboxAlertSettings inbox={inbox} />
        </div>
        <OpenRequestOrderChoice inbox={inbox} />
      </header>
      {openStreams.length === 0 ? (
        <EmptyState icon={<InboxIcon size={18} />} title={t("station.noRequest")} hint={t("station.noRequestHint")} />
      ) : (
        <ul className="station-request-list">{openStreams.map(lineOf)}</ul>
      )}
      {settledToday.length > 0 && (
        <>
          <button
            type="button"
            className="station-settled-toggle"
            aria-expanded={isSettledExpanded}
            onClick={toggleSettled}
          >
            {t("station.settledToday", { count: settledToday.length })}
          </button>
          {isSettledExpanded && <ul className="station-request-list">{settledShown.map(lineOf)}</ul>}
        </>
      )}
    </section>
  );
}
