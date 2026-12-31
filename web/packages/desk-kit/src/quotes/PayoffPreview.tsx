import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { addQuoteMessages } from "../i18n/quoteMessages";
import { type Ahead, PayoffDateAndVolatility, today } from "./PayoffDateAndVolatility";
import { type PayoffLeg, payoffAtExpiry, payoffSummaryOf, spotRangeOf } from "./payoff";
import { chanceOfGain, gainAhead, type PayoffMarket } from "./payoffAhead";
import { type PayoffSentence, payoffSentenceOf } from "./payoffSentence";
import type { ClientSide } from "./quoteStreams";

import "./PayoffSentence.css";

addQuoteMessages();

const width = 280;
const height = 110;
const samples = 64;
const daysPerYear = 365;

type PayoffPreviewProps = {
  side?: ClientSide;
  isEstimated?: boolean;
  legs: readonly PayoffLeg[];
  premiumPerPackage: number | null;
  units: number;
  market?: PayoffMarket | null;
};

export function PayoffPreview({
  legs,
  premiumPerPackage,
  units,
  side = "Buy",
  isEstimated = false,
  market = null,
}: Readonly<PayoffPreviewProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clipId = useId();
  const [ahead, setAhead] = useState<Ahead>(today);
  const premium = premiumPerPackage ?? 0;
  const summary = payoffSummaryOf(legs, premium, units);
  const [from, to] = spotRangeOf(legs, market ? [...summary.breakevens, market.spot] : summary.breakevens);
  const spots = Array.from({ length: samples + 1 }, (_, index) => from + ((to - from) * index) / samples);
  const values = spots.map((spot) => payoffAtExpiry(legs, premium, units, spot));
  const priced = premiumPerPackage === null ? null : market;
  const gainAt = (spot: number, on: PayoffMarket) =>
    gainAhead(legs, premium, units, on, {
      spot,
      yearsAhead: ahead.days / daysPerYear,
      volatilityShift: ahead.volatilityPoints / 100,
    });
  const valuesAhead = priced ? spots.map((spot) => gainAt(spot, priced)) : [];
  const [lowest, highest] = [Math.min(0, ...values, ...valuesAhead), Math.max(0, ...values, ...valuesAhead)];
  const span = highest - lowest || 1;
  const x = (spot: number) => ((spot - from) / (to - from)) * width;
  const y = (value: number) => height - ((value - lowest) / span) * height;
  const lineOf = (gains: readonly number[]) =>
    spots.map((spot, index) => `${x(spot).toFixed(1)},${y(gains[index] ?? 0).toFixed(1)}`).join(" ");
  const line = lineOf(values);
  const area = `0,${y(0).toFixed(1)} ${line} ${width},${y(0).toFixed(1)}`;
  const amount = (value: number | null) =>
    value === null ? t("quotes.payoff.unlimited") : formatters.price.format(value);
  return (
    <figure className="payoff-preview" aria-label={t("quotes.payoff.title")}>
      <figcaption className="payoff-preview-caption">
        {premiumPerPackage === null
          ? t("quotes.payoff.beforeThePrice")
          : t(captionOf(side, isEstimated), {
              price: formatters.price.format(premiumPerPackage * (side === "Buy" ? 1 : -1)),
            })}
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
        {summary.breakevens
          .filter((spot) => spot >= from && spot <= to)
          .map((spot) => (
            <line key={spot} x1={x(spot)} x2={x(spot)} y1="0" y2={height} className="payoff-breakeven" />
          ))}
        <polyline points={line} className="payoff-line" />
        {priced && (
          <>
            <line x1={x(priced.spot)} x2={x(priced.spot)} y1="0" y2={height} className="payoff-spot" />
            <polyline points={lineOf(valuesAhead)} className="payoff-ahead" />
          </>
        )}
      </svg>
      {priced && (
        <>
          <div className="payoff-legend">
            <LegendOf line="payoff-line" text={t("quotes.ahead.atExpiry")} />
            <LegendOf line="payoff-ahead" text={t("quotes.ahead.atTheDate")} />
          </div>
          <PayoffDateAndVolatility
            ahead={ahead}
            daysToExpiry={Math.ceil(priced.yearsToExpiry * daysPerYear)}
            gainAtTheSpot={gainAt(priced.spot, priced)}
            onChange={setAhead}
          />
        </>
      )}
      {premiumPerPackage !== null && (
        <SentenceOfThePayoff sentence={payoffSentenceOf(legs, premiumPerPackage, units)} isEstimated={isEstimated} />
      )}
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
        {priced && (
          <div title={t("quotes.ahead.chanceHint")}>
            <dt>{t("quotes.ahead.chance")}</dt>
            <dd>{formatters.percent.format(chanceOfGain(legs, premium, summary.breakevens, priced))}</dd>
          </div>
        )}
      </dl>
    </figure>
  );
}

function LegendOf({ line, text }: Readonly<{ line: string; text: string }>) {
  return (
    <span>
      <svg viewBox="0 0 20 8" aria-hidden="true">
        <line x1="0" x2="20" y1="4" y2="4" className={line} />
      </svg>
      {text}
    </span>
  );
}

function captionOf(side: ClientSide, isEstimated: boolean) {
  if (isEstimated) {
    return "quotes.payoff.estimated";
  }
  return side === "Buy" ? "quotes.payoff.atThePrice" : "quotes.payoff.soldAtThePrice";
}

function SentenceOfThePayoff({ sentence, isEstimated }: Readonly<{ sentence: PayoffSentence; isEstimated: boolean }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const price = (value: number) => formatters.price.format(value);
  const strike = (value: number) => formatters.strike.format(value);
  const profit = sentence.profit;
  const profitText = () => {
    switch (profit.kind) {
      case "above":
      case "below":
        return t(`quotes.payoff.sentence.profit.${profit.kind}`, { level: strike(profit.level) });
      case "between":
      case "outside":
        return t(`quotes.payoff.sentence.profit.${profit.kind}`, {
          low: strike(profit.low),
          high: strike(profit.high),
        });
      default:
        return t(`quotes.payoff.sentence.profit.${profit.kind}`);
    }
  };
  return (
    <ul className="payoff-sentence">
      <li>
        {t(`quotes.payoff.sentence.${isEstimated ? "estimated" : "firm"}.${sentence.premium.kind}`, {
          amount: price(sentence.premium.amount),
        })}
      </li>
      <li>
        {sentence.mostLoss === null
          ? t("quotes.payoff.sentence.unlimitedLoss")
          : t("quotes.payoff.sentence.mostLoss", { amount: price(sentence.mostLoss) })}
      </li>
      <li>{profitText()}</li>
    </ul>
  );
}
