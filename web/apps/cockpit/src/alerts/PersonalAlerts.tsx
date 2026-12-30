import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { alertArrivals, type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useEffect, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { limitUsagesOf } from "../quotes/limitUsage";
import {
  type AlertDirection,
  type AlertMeasure,
  alertDirections,
  alertMeasures,
  alertsReachedBy,
  type DeskReadings,
  markedReached,
  mostPersonalAlerts,
  type PersonalAlert,
  watchedUnderlyingsOf,
} from "./alertRules";
import { readMarketOf } from "./deskReadings";
import { usePersonalAlerts } from "./usePersonalAlerts";
import "./PersonalAlerts.css";

addCockpitViewMessages();

const readingsRefreshInMilliseconds = 5_000;

type PersonalAlertsProps = {
  readMarket?: typeof readMarketOf;
  browserAlerts?: BrowserAlerts;
};

function useAlertText() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (alert: PersonalAlert) =>
    t(`personalAlerts.${alert.direction}`, {
      measure: t(`personalAlerts.measures.${alert.measure}`),
      underlying: alert.underlyingSymbol ?? "",
      level:
        alert.measure === "spot"
          ? formatters.price.format(alert.level)
          : `${formatters.volatilityPoints.format(alert.level * 100)} %`,
    }).trim();
}

function AlertForm({ onAdd }: Readonly<{ onAdd: (alert: PersonalAlert) => void }>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const formId = useId();
  const [measure, setMeasure] = useState<AlertMeasure>("spot");
  const [underlying, setUnderlying] = useState("BTC");
  const [direction, setDirection] = useState<AlertDirection>("above");
  const [level, setLevel] = useState("");
  const add = (event: FormEvent) => {
    event.preventDefault();
    const typed = amountToWire(level, language);
    const underlyingSymbol = measure === "limit" ? null : underlying.trim().toUpperCase();
    if (typed === null || underlyingSymbol === "") {
      toast.error(t("personalAlerts.invalid"));
      return;
    }
    onAdd({
      id: crypto.randomUUID(),
      measure,
      underlyingSymbol,
      direction,
      level: measure === "spot" ? Number(typed) : Number(typed) / 100,
      reachedAt: null,
    });
    setLevel("");
  };
  return (
    <form className="personal-alerts-form" onSubmit={add}>
      <label htmlFor={`${formId}-measure`}>{t("personalAlerts.measure")}</label>
      <select
        id={`${formId}-measure`}
        value={measure}
        onChange={(event) => setMeasure(event.target.value as AlertMeasure)}
      >
        {alertMeasures.map((choice) => (
          <option key={choice} value={choice}>
            {t(`personalAlerts.measures.${choice}`)}
          </option>
        ))}
      </select>
      {measure !== "limit" && (
        <>
          <label htmlFor={`${formId}-underlying`}>{t("personalAlerts.underlying")}</label>
          <Input
            id={`${formId}-underlying`}
            value={underlying}
            maxLength={16}
            onChange={(event) => setUnderlying(event.target.value)}
          />
        </>
      )}
      <label htmlFor={`${formId}-direction`}>{t("personalAlerts.direction")}</label>
      <select
        id={`${formId}-direction`}
        value={direction}
        onChange={(event) => setDirection(event.target.value as AlertDirection)}
      >
        {alertDirections.map((choice) => (
          <option key={choice} value={choice}>
            {t(`personalAlerts.directions.${choice}`)}
          </option>
        ))}
      </select>
      <label htmlFor={`${formId}-level`}>
        {t(measure === "spot" ? "personalAlerts.level" : "personalAlerts.levelInPercent")}
      </label>
      <Input
        id={`${formId}-level`}
        inputMode="decimal"
        value={level}
        onChange={(event) => setLevel(event.target.value)}
      />
      <Button type="submit" size="sm">
        {t("personalAlerts.add")}
      </Button>
    </form>
  );
}

type PersonalAlertListProps = Pick<ReturnType<typeof usePersonalAlerts>, "alerts" | "changeAlerts">;

function PersonalAlertList({ alerts, changeAlerts }: Readonly<PersonalAlertListProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const textOf = useAlertText();
  return (
    <div className="personal-alerts">
      <h3 className="panel-title">{t("personalAlerts.title")}</h3>
      {alerts.length === 0 && <p className="panel-hint">{t("personalAlerts.none")}</p>}
      <ul className="personal-alerts-list">
        {alerts.map((alert) => (
          <li key={alert.id} data-reached={alert.reachedAt !== null}>
            <span>{textOf(alert)}</span>
            {alert.reachedAt !== null && (
              <span className="panel-hint">
                {t("personalAlerts.reachedAt", { time: formatters.time.format(alert.reachedAt) })}
              </span>
            )}
            <Button
              type="button"
              size="sm"
              variant="ghost"
              aria-label={t("personalAlerts.remove", { alert: textOf(alert) })}
              onClick={() => changeAlerts((current) => current.filter((kept) => kept.id !== alert.id))}
            >
              ×
            </Button>
          </li>
        ))}
      </ul>
      {alerts.length < mostPersonalAlerts && (
        <AlertForm onAdd={(alert) => changeAlerts((current) => [...current, alert].slice(0, mostPersonalAlerts))} />
      )}
      <p className="panel-hint">{t("personalAlerts.hint")}</p>
    </div>
  );
}

export function PersonalAlertsPanel() {
  return <PersonalAlertList {...usePersonalAlerts()} />;
}

function useDeskReadings(alerts: readonly PersonalAlert[], readMarket: typeof readMarketOf) {
  const client = useDeskQuoteRequests();
  const underlyings = watchedUnderlyingsOf(alerts);
  const watchesLimits = alerts.some((alert) => alert.measure === "limit" && alert.reachedAt === null);
  return useQuery({
    queryKey: ["personal-alert-readings", underlyings, watchesLimits],
    enabled: underlyings.length > 0 || watchesLimits,
    refetchInterval: readingsRefreshInMilliseconds,
    refetchIntervalInBackground: true,
    queryFn: async (): Promise<DeskReadings> => {
      const [markets, desk] = await Promise.all([
        Promise.allSettled(underlyings.map(async (symbol) => [symbol, await readMarket(symbol)] as const)),
        watchesLimits ? client.describeDesk().catch(() => null) : null,
      ]);
      return {
        markets: new Map(markets.flatMap((market) => (market.status === "fulfilled" ? [market.value] : []))),
        highestLimitShare: desk ? Math.max(...limitUsagesOf(desk).map((usage) => usage.share)) : null,
      };
    },
  }).data;
}

export function PersonalAlerts({
  readMarket = readMarketOf,
  browserAlerts = notificationAlerts,
}: Readonly<PersonalAlertsProps>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const textOf = useAlertText();
  const { alerts, changeAlerts } = usePersonalAlerts();
  const readings = useDeskReadings(alerts, readMarket);
  useEffect(() => {
    const reached = readings ? alertsReachedBy(alerts, readings) : [];
    if (reached.length === 0) {
      return;
    }
    changeAlerts((current) => markedReached(current, reached, clock.now()));
    const arrivals = reached.map((alert) => ({ requestId: `personal-alert-${alert.id}`, text: textOf(alert) }));
    for (const arrival of arrivals) {
      toast.warning(arrival.text);
    }
    alertArrivals(arrivals, t("personalAlerts.title"), document.visibilityState === "hidden", browserAlerts);
  }, [alerts, readings, changeAlerts, clock, textOf, t, browserAlerts]);
  const waiting = alerts.filter((alert) => alert.reachedAt === null).length;
  return (
    <Popover>
      <PopoverTrigger asChild>
        <Button type="button" size="sm" variant="outline">
          {t("personalAlerts.open", { count: waiting })}
        </Button>
      </PopoverTrigger>
      <PopoverContent align="end" className="personal-alerts-popover">
        <PersonalAlertList alerts={alerts} changeAlerts={changeAlerts} />
      </PopoverContent>
    </Popover>
  );
}
