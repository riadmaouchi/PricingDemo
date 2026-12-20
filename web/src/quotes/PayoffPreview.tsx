import { useId } from "react";
import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { addQuoteMessages } from "../i18n/quoteMessages";
import { type PayoffLeg, payoffAtExpiry, payoffSummaryOf, spotRangeOf } from "./payoff";

addQuoteMessages();

const width = 280;
const height = 110;
const samples = 64;

type PayoffPreviewProps = {
  legs: readonly PayoffLeg[];
  premiumPerPackage: number | null;
  quantity: number;
};

export function PayoffPreview({ legs, premiumPerPackage, quantity }: Readonly<PayoffPreviewProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clipId = useId();
  const premium = premiumPerPackage ?? 0;
  const summary = payoffSummaryOf(legs, premium, quantity);
  const [from, to] = spotRangeOf(legs);
  const spots = Array.from({ length: samples + 1 }, (_, index) => from + ((to - from) * index) / samples);
  const values = spots.map((spot) => payoffAtExpiry(legs, premium, quantity, spot));
  const [lowest, highest] = [Math.min(0, ...values), Math.max(0, ...values)];
  const span = highest - lowest || 1;
  const x = (spot: number) => ((spot - from) / (to - from)) * width;
  const y = (value: number) => height - ((value - lowest) / span) * height;
  const line = spots.map((spot, index) => `${x(spot).toFixed(1)},${y(values[index] ?? 0).toFixed(1)}`).join(" ");
  const area = `0,${y(0).toFixed(1)} ${line} ${width},${y(0).toFixed(1)}`;
  const amount = (value: number | null) =>
    value === null ? t("quotes.payoff.unlimited") : formatters.price.format(value);
  return (
    <figure className="payoff-preview" aria-label={t("quotes.payoff.title")}>
      <figcaption className="payoff-preview-caption">
        {premiumPerPackage === null
          ? t("quotes.payoff.beforeThePrice")
          : t("quotes.payoff.atThePrice", { price: formatters.price.format(premiumPerPackage) })}
      </figcaption>
      <svg viewBox={`0 0 ${width} ${height}`} className="payoff-chart" role="img" aria-label={t("quotes.payoff.chart")}>
        <defs>
          <clipPath id={`${clipId}-gain`}>
            <rect x="0" y="0" width={width} height={y(0)} />
          </clipPath>
          <clipPath id={`${clipId}-loss`}>
            <rect x="0" y={y(0)} width={width} height={height - y(0)} />
          </clipPath>
        </defs>
        <polygon points={area} className="payoff-gain" clipPath={`url(#${clipId}-gain)`} />
        <polygon points={area} className="payoff-loss" clipPath={`url(#${clipId}-loss)`} />
        <line x1="0" x2={width} y1={y(0)} y2={y(0)} className="payoff-zero" />
        <polyline points={line} className="payoff-line" />
      </svg>
      <dl className="payoff-summary">
        <div>
          <dt>{t("quotes.payoff.maxGain")}</dt>
          <dd className="payoff-summary-gain">{amount(summary.maxGain)}</dd>
        </div>
        <div>
          <dt>{t("quotes.payoff.maxLoss")}</dt>
          <dd className="payoff-summary-loss">{amount(summary.maxLoss)}</dd>
        </div>
        <div>
          <dt>{t("quotes.payoff.breakevens")}</dt>
          <dd>
            {summary.breakevens.length === 0
              ? "—"
              : summary.breakevens.map((spot) => formatters.strike.format(spot)).join(" · ")}
          </dd>
        </div>
      </dl>
    </figure>
  );
}
