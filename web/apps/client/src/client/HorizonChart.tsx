import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { type PayoffLeg, payoffAtExpiry } from "@pricing/desk-kit/quotes/payoff";
import type { PayoffMarket } from "@pricing/desk-kit/quotes/payoffAhead";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { addSimpleTradeMessages } from "../i18n/simpleTradeMessages";
import { coneOf, onTheScale, type PriceScale } from "./horizon";
import "./HorizonChart.css";

addSimpleTradeMessages();

export type DrawnGain = { legs: readonly PayoffLeg[]; premium: number };

const nowOnTheChart = 38;
const profilePoints = 60;

type HorizonChartProps = {
  market: PayoffMarket;
  history: readonly number[];
  scale: PriceScale;
  targets?: readonly number[];
  onTarget?: (price: number) => void;
  gain: DrawnGain | undefined;
  expiry: string;
};

export function HorizonChart({
  market,
  history,
  scale,
  targets = [],
  onTarget,
  gain,
  expiry,
}: Readonly<HorizonChartProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clipId = useId();
  const [target = market.spot] = targets;
  const height = (price: number) => 100 - ((price - scale.lowest) / (scale.highest - scale.lowest)) * 100;
  const past = [...history, market.spot]
    .map(
      (price, index) =>
        `${((index / Math.max(history.length, 1)) * nowOnTheChart).toFixed(2)},${height(price).toFixed(2)}`,
    )
    .join(" ");
  const cone = coneOf(market);
  const ahead = (share: number) => (nowOnTheChart + share * (100 - nowOnTheChart)).toFixed(2);
  const band = [
    ...cone.map((point) => `${ahead(point.share)},${height(point.high).toFixed(2)}`),
    ...cone.toReversed().map((point) => `${ahead(point.share)},${height(point.low).toFixed(2)}`),
  ].join(" ");
  const profile = profileOf(gain, scale);
  return (
    <figure className="horizon" aria-label={t("simpleTrade.chart")}>
      <div className="horizon-drawing">
        <svg className="horizon-prices" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">
          <polygon points={band} className="horizon-cone" />
          <line x1="0" x2="100" y1={height(market.spot)} y2={height(market.spot)} className="horizon-spot" />
          <polyline points={past} className="horizon-past" />
          {targets.map((price) => (
            <line
              key={price}
              x1={nowOnTheChart}
              y1={height(market.spot)}
              x2="100"
              y2={height(price)}
              className="horizon-expected"
            />
          ))}
        </svg>
        <div className="horizon-expiry">
          <svg className="horizon-profile" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">
            <clipPath id={`${clipId}-gain`}>
              <rect x="50" y="0" width="50" height="100" />
            </clipPath>
            <clipPath id={`${clipId}-loss`}>
              <rect x="0" y="0" width="50" height="100" />
            </clipPath>
            <polygon points={profile} className="horizon-gain" clipPath={`url(#${clipId}-gain)`} />
            <polygon points={profile} className="horizon-loss" clipPath={`url(#${clipId}-loss)`} />
          </svg>
          {onTarget && (
            <input
              type="range"
              className="horizon-target"
              aria-label={t("simpleTrade.target")}
              aria-valuetext={formatters.price.format(target)}
              min={scale.lowest}
              max={scale.highest}
              step={scale.step}
              value={target}
              onChange={(event) => onTarget(onTheScale(Number(event.target.value), scale))}
            />
          )}
          {targets.map((price) => (
            <span key={price} className="horizon-target-price" style={{ top: `${height(price)}%` }}>
              {formatters.strike.format(price)}
            </span>
          ))}
        </div>
      </div>
      <div className="horizon-times">
        <span>{t("simpleTrade.aDayAgo")}</span>
        <span>{t("simpleTrade.now", { price: formatters.price.format(market.spot) })}</span>
        <span>{expiry}</span>
      </div>
      <figcaption>{t(onTarget ? "simpleTrade.legend" : "simpleTrade.legendOfTheChain")}</figcaption>
    </figure>
  );
}

function profileOf(drawn: DrawnGain | undefined, scale: PriceScale): string {
  if (!drawn) {
    return "";
  }
  const gains = Array.from({ length: profilePoints + 1 }, (_, index) => {
    const price = scale.lowest + ((scale.highest - scale.lowest) * index) / profilePoints;
    return payoffAtExpiry(drawn.legs, drawn.premium, 1, price);
  });
  const widest = Math.max(...gains.map(Math.abs)) || 1;
  const outline = gains.map(
    (gain, index) => `${(50 + (gain / widest) * 50).toFixed(2)},${(100 - (index / profilePoints) * 100).toFixed(2)}`,
  );
  return ["50,100", ...outline, "50,0"].join(" ");
}
