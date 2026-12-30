import { useId } from "react";
import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import "./PayoffDateAndVolatility.css";

export type Ahead = { days: number; volatilityPoints: number };

export const today: Ahead = { days: 0, volatilityPoints: 0 };

const mostVolatilityPoints = 30;

type PayoffDateAndVolatilityProps = {
  ahead: Ahead;
  daysToExpiry: number;
  gainAtTheSpot: number;
  onChange: (ahead: Ahead) => void;
};

export function PayoffDateAndVolatility({
  ahead,
  daysToExpiry,
  gainAtTheSpot,
  onChange,
}: Readonly<PayoffDateAndVolatilityProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const daysId = useId();
  const volatilityId = useId();
  const dayShown = ahead.days === 0 ? t("quotes.ahead.today") : t("quotes.ahead.inDays", { count: ahead.days });
  const volatilityShown = t("quotes.ahead.points", {
    points: formatters.volatilityPoints.format(ahead.volatilityPoints),
  });
  return (
    <div className="payoff-ahead-choice">
      <label htmlFor={daysId}>{t("quotes.ahead.date")}</label>
      <input
        id={daysId}
        type="range"
        min={0}
        max={daysToExpiry}
        value={ahead.days}
        aria-valuetext={dayShown}
        onChange={(event) => onChange({ ...ahead, days: Number(event.target.value) })}
      />
      <span>{dayShown}</span>
      <label htmlFor={volatilityId}>{t("quotes.ahead.volatility")}</label>
      <input
        id={volatilityId}
        type="range"
        min={-mostVolatilityPoints}
        max={mostVolatilityPoints}
        value={ahead.volatilityPoints}
        aria-valuetext={volatilityShown}
        onChange={(event) => onChange({ ...ahead, volatilityPoints: Number(event.target.value) })}
      />
      <span>{volatilityShown}</span>
      <p>
        {t("quotes.ahead.atTheSpot")}{" "}
        <strong className={gainAtTheSpot < 0 ? "payoff-summary-loss" : "payoff-summary-gain"}>
          {formatters.priceChange.format(gainAtTheSpot)}
        </strong>
      </p>
    </div>
  );
}
