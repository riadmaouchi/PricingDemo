import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { XIcon } from "lucide-react";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { directionTo, mostPriceAlerts, type PriceAlert } from "./priceAlerts";
import { describeSpotHistory, useSpotHistory } from "./spotHistory";
import { usePriceAlerts } from "./usePriceAlerts";
import "./PriceAlertsPanel.css";

type PriceAlertsPanelProps = { underlyings: readonly string[]; readSpotHistory?: typeof describeSpotHistory };

export function PriceAlertsPanel({
  underlyings,
  readSpotHistory = describeSpotHistory,
}: Readonly<PriceAlertsPanelProps>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const underlyingId = useId();
  const levelId = useId();
  const { alerts, changeAlerts } = usePriceAlerts();
  const [chosen, setChosen] = useState<string | null>(null);
  const [typedLevel, setTypedLevel] = useState("");
  const underlyingSymbol = chosen ?? underlyings[0] ?? "";
  const spot = useSpotHistory(underlyingSymbol, readSpotHistory).data?.Spot ?? null;
  const level = Number(amountToWire(typedLevel, language) ?? Number.NaN);
  const isFull = alerts.length >= mostPriceAlerts;
  const canAdd = level > 0 && spot !== null && !isFull;
  return (
    <section className="price-alerts" aria-label={t("priceAlerts.title")}>
      <h2 className="panel-title">{t("priceAlerts.title")}</h2>
      <form
        className="price-alerts-form"
        onSubmit={(event) => {
          event.preventDefault();
          if (!canAdd) {
            return;
          }
          const alert: PriceAlert = {
            id: crypto.randomUUID(),
            underlyingSymbol,
            direction: directionTo(level, spot),
            level,
            reachedAt: null,
          };
          changeAlerts((current) => [...current, alert]);
          setTypedLevel("");
        }}
      >
        <label htmlFor={underlyingId}>{t("priceAlerts.when")}</label>
        <select id={underlyingId} value={underlyingSymbol} onChange={(event) => setChosen(event.target.value)}>
          {underlyings.map((symbol) => (
            <option key={symbol}>{symbol}</option>
          ))}
        </select>
        <label htmlFor={levelId}>{t("priceAlerts.reaches")}</label>
        <Input
          id={levelId}
          inputMode="decimal"
          className="price-alerts-level"
          autoComplete="off"
          value={typedLevel}
          onChange={(event) => setTypedLevel(event.target.value)}
        />
        <Button type="submit" size="sm" disabled={!canAdd}>
          {t("priceAlerts.add")}
        </Button>
      </form>
      {alerts.length > 0 && (
        <ul className="price-alerts-list" aria-label={t("priceAlerts.title")}>
          {alerts.map((alert) => (
            <AlertLine
              key={alert.id}
              alert={alert}
              onRemove={() => changeAlerts((current) => current.filter((candidate) => candidate.id !== alert.id))}
            />
          ))}
        </ul>
      )}
      <p className="price-alerts-hint">
        {isFull ? t("priceAlerts.full", { count: mostPriceAlerts }) : t("priceAlerts.whileOpen")}
      </p>
    </section>
  );
}

function AlertLine({ alert, onRemove }: Readonly<{ alert: PriceAlert; onRemove: () => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const text = t(`priceAlerts.${alert.direction}`, {
    underlying: alert.underlyingSymbol,
    level: formatters.price.format(alert.level),
  });
  return (
    <li data-reached={alert.reachedAt !== null}>
      <span>{text}</span>
      {alert.reachedAt !== null && (
        <span className="price-alerts-reached">
          {t("priceAlerts.reachedAt", { when: formatters.appointment.format(alert.reachedAt) })}
        </span>
      )}
      <Button
        type="button"
        variant="ghost"
        size="icon-xs"
        aria-label={t("priceAlerts.remove", { alert: text })}
        onClick={onRemove}
      >
        <XIcon aria-hidden="true" />
      </Button>
    </li>
  );
}
