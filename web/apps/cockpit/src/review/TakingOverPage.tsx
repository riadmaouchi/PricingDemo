import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf, expiryNameOf, optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { type ReactNode, useId } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "wouter";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { totalFeesOf } from "../quotes/executionFees";
import { limitNamesOf } from "../quotes/limitUsage";
import { HandoverNoteCard } from "./HandoverNoteCard";
import type { TakingOver as Reading } from "./takingOver";
import { useHandoverNotes } from "./useHandoverNotes";
import { useTakingOver } from "./useTakingOver";
import "./TakingOverPage.css";

addCockpitViewMessages();

const positionsNamed = 6;

type PartName = "changes" | "result" | "limits" | "marks" | "expiries" | "news";

function Part({ name, to, children }: Readonly<{ name: PartName; to: string; children: ReactNode }>) {
  const { t } = useTranslation();
  const titleId = useId();
  return (
    <section className="taking-over-part" aria-labelledby={titleId}>
      <header>
        <h3 id={titleId} className="panel-title">
          {t(`takingOver.${name}.title`)}
        </h3>
        <Link href={to} className="taking-over-link">
          {t(`takingOver.${name}.open`)}
        </Link>
      </header>
      {children}
    </section>
  );
}

const Unavailable = () => {
  const { t } = useTranslation();
  return (
    <p className="panel-hint" role="status">
      {t("takingOver.unavailablePart")}
    </p>
  );
};

function signOf(amount: number | null) {
  if (!amount) {
    return undefined;
  }
  return amount > 0 ? "positive" : "negative";
}

function useAmounts() {
  const formatters = useDeskFormatters();
  const language = formatters.amount.resolvedOptions().locale;
  const signed = new Intl.NumberFormat(language, { maximumFractionDigits: 0, signDisplay: "exceptZero" });
  const points = new Intl.NumberFormat(language, { maximumFractionDigits: 2, signDisplay: "exceptZero" });
  return { formatters, signed, points };
}

function Changes({ reading }: Readonly<{ reading: Reading }>) {
  const { t } = useTranslation();
  const { formatters, signed } = useAmounts();
  const named = reading.positionsTraded.slice(0, positionsNamed);
  return (
    <Part name="changes" to="/requests">
      {reading.haltedSince !== null && (
        <p role="alert" className="taking-over-urgent">
          {t("takingOver.changes.halted", { at: formatters.appointment.format(reading.haltedSince) })}
        </p>
      )}
      <p>
        {t(reading.isTruncated ? "takingOver.changes.requestsAtLeast" : "takingOver.changes.requests", {
          traded: formatters.amount.format(reading.traded),
          count: reading.settled,
        })}{" "}
        {t("takingOver.changes.hedges", {
          count: reading.hedges.length,
          fees: formatters.amount.format(Math.round(totalFeesOf(reading.hedges))),
        })}
      </p>
      {named.length > 0 && (
        <ul className="taking-over-list" aria-label={t("takingOver.changes.positions")}>
          {named.map((position) => (
            <li key={position.optionId}>
              <span>{optionNameOf(position, formatters)}</span>
              <span className="taking-over-figure">{signed.format(position.netQuantity)}</span>
            </li>
          ))}
        </ul>
      )}
      {reading.positionsTraded.length > named.length && (
        <p className="panel-hint">
          {t("takingOver.changes.more", { count: reading.positionsTraded.length - named.length })}
        </p>
      )}
      {reading.liftedHalts.map((halt) => (
        <p key={halt.HaltedAtUnixMilliseconds}>
          {t("takingOver.changes.liftedHalt", {
            from: formatters.appointment.format(halt.HaltedAtUnixMilliseconds),
            to: formatters.appointment.format(halt.LiftedAtUnixMilliseconds),
            reason: halt.Reason,
          })}
        </p>
      ))}
    </Part>
  );
}

function Result({ reading }: Readonly<{ reading: Reading }>) {
  const { t } = useTranslation();
  const { signed } = useAmounts();
  const options = reading.options?.amount ?? null;
  const total = options === null || reading.hedgeResult === null ? null : options + reading.hedgeResult;
  const dollars = (amount: number | null) =>
    amount === null ? t("dayReport.unknown") : signed.format(Math.round(amount) || 0);
  const notMeasured = reading.options ? reading.options.options - reading.options.optionsMeasured : 0;
  return (
    <Part name="result" to="/positions">
      <dl className="taking-over-list">
        {(
          [
            ["total", total],
            ["options", options],
            ["hedges", reading.hedgeResult],
          ] as const
        ).map(([line, amount]) => (
          <div key={line} data-sign={signOf(amount)}>
            <dt>{t(`takingOver.result.${line}`)}</dt>
            <dd className="taking-over-figure">{dollars(amount)}</dd>
          </div>
        ))}
      </dl>
      {notMeasured > 0 && <p className="panel-hint">{t("takingOver.result.notMeasured", { count: notMeasured })}</p>}
    </Part>
  );
}

function Limits({ reading }: Readonly<{ reading: Reading }>) {
  const { t } = useTranslation();
  const { formatters } = useAmounts();
  return (
    <Part name="limits" to="/positions">
      <ul className="taking-over-list">
        {reading.limits.map((limit) => (
          <li key={`${limit.label}|${limit.underlyingSymbol}`} data-level={limit.level}>
            <span>{t(`riskStrip.${limit.label}`, limitNamesOf(limit, formatters.expiry))}</span>
            <span className="taking-over-figure">{formatters.percent.format(limit.share)}</span>
          </li>
        ))}
      </ul>
    </Part>
  );
}

function Marks({ reading, readAt }: Readonly<{ reading: Reading; readAt: number }>) {
  const { t } = useTranslation();
  const { formatters, points } = useAmounts();
  return (
    <Part name="marks" to="/parameters">
      {reading.marks === null && <Unavailable />}
      {reading.marks?.length === 0 && <p className="panel-hint">{t("takingOver.marks.none")}</p>}
      {reading.marks !== null && reading.marks.length > 0 && (
        <ul className="taking-over-list">
          {reading.marks.map((held) => (
            <li
              key={`${held.UnderlyingSymbol}|${held.ExpiryDate}`}
              data-level={held.isEndingSoon ? "close" : undefined}
            >
              <span>
                {t("takingOver.marks.held", {
                  chain: chainNameOf(held.UnderlyingSymbol, held.ExpiryDate, formatters),
                  shift: points.format(held.AtTheMoneyShift),
                  skew: points.format(held.SkewShift),
                  trader: held.ChangedBy,
                })}
              </span>
              <span className="taking-over-figure">
                {relativeTimeOf(held.BackToTheMarketAtUnixMilliseconds, readAt, formatters.relativeTime)}
              </span>
            </li>
          ))}
        </ul>
      )}
    </Part>
  );
}

function Expiries({ reading }: Readonly<{ reading: Reading }>) {
  const { t } = useTranslation();
  const { formatters } = useAmounts();
  return (
    <Part name="expiries" to="/station">
      {reading.expiries.length === 0 ? (
        <p className="panel-hint">{t("takingOver.expiries.none")}</p>
      ) : (
        <ul className="taking-over-list">
          {reading.expiries.map((expiry) => (
            <li key={expiry.expiryDate} data-level={expiry.countdown.kind === "today" ? "close" : undefined}>
              <span>
                {expiryNameOf(expiry.expiryDate, formatters)} {expiry.underlyings.join(" ")}
              </span>
              <span className="taking-over-figure">
                {t("positions.expiries.holding", {
                  count: expiry.openPositions,
                  contracts: formatters.amount.format(expiry.contracts),
                })}
              </span>
            </li>
          ))}
        </ul>
      )}
    </Part>
  );
}

function News({ reading }: Readonly<{ reading: Reading }>) {
  const { t } = useTranslation();
  const { formatters } = useAmounts();
  const { events, announcements } = reading;
  return (
    <Part name="news" to="/news">
      {(events === null || announcements === null) && <Unavailable />}
      {events?.length === 0 && announcements?.length === 0 && <p className="panel-hint">{t("takingOver.news.none")}</p>}
      <ul className="taking-over-list">
        {(events ?? []).map((event) => (
          <li key={`${event.kind}|${event.scheduledAt}`} data-level="close">
            <span>{t(`economicEvents.${event.kind}`)}</span>
            <time className="taking-over-figure" dateTime={event.scheduledAt}>
              {formatters.appointment.format(Date.parse(event.scheduledAt))}
            </time>
          </li>
        ))}
        {(announcements ?? []).map((announcement) => (
          <li key={`${announcement.venue}|${announcement.publishedAt}|${announcement.title}`}>
            <span>
              {announcement.venue} · {t(`news.venues.kinds.${announcement.kind}`)} · {announcement.title}
            </span>
          </li>
        ))}
      </ul>
    </Part>
  );
}

function LatestHandover() {
  const { t } = useTranslation();
  const { data: notes, isError } = useHandoverNotes();
  const latest = notes?.[0];
  if (isError) {
    return <p role="alert">{t("handover.unavailable")}</p>;
  }
  return latest ? <HandoverNoteCard note={latest} /> : null;
}

export function TakingOverPage() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { since, isKnown, reading } = useTakingOver();
  if (reading.isPending) {
    return <LoadingState label={t("takingOver.loading")} />;
  }
  if (!reading.data) {
    return <p role="alert">{t("takingOver.unavailable")}</p>;
  }
  const { takingOver, readAt } = reading.data;
  return (
    <section className="taking-over" aria-label={t("takingOver.title")}>
      <header>
        <h2 className="panel-title">{t("takingOver.title")}</h2>
        <p className="panel-hint">
          {t(isKnown ? "takingOver.since" : "takingOver.sinceMidnight", { at: formatters.appointment.format(since) })}
        </p>
      </header>
      <LatestHandover />
      <div className="taking-over-parts">
        <Changes reading={takingOver} />
        <Result reading={takingOver} />
        <Limits reading={takingOver} />
        <Marks reading={takingOver} readAt={readAt} />
        <Expiries reading={takingOver} />
        <News reading={takingOver} />
      </div>
    </section>
  );
}
