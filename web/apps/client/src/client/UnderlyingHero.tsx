import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import { AtTheMoneyTermStrip } from "./AtTheMoneyTermStrip";
import { describeAtTheMoneyTerms } from "./atTheMoneyTerms";
import { marketContextOf } from "./marketContext";
import {
  atTheMoneyVolatilityOf,
  changeOverADayOf,
  describeSpotHistory,
  sparklineOf,
  useSpotHistory,
} from "./spotHistory";
import "./UnderlyingHero.css";

const sparklineWidth = 160;
const sparklineHeight = 40;

type UnderlyingHeroProps = {
  board: TraderBoard;
  rows: readonly StrikeRow[];
  now: number;
  readSpotHistory?: typeof describeSpotHistory;
  readTerms?: typeof describeAtTheMoneyTerms;
};

export function UnderlyingHero({
  board,
  rows,
  now,
  readSpotHistory = describeSpotHistory,
  readTerms = describeAtTheMoneyTerms,
}: Readonly<UnderlyingHeroProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const context = marketContextOf(board, now);
  const history = useSpotHistory(context.underlyingSymbol, readSpotHistory).data;
  const change = context.spot === null ? null : changeOverADayOf(context.spot, history?.PriceADayBefore);
  const prices = [...(history?.Prices ?? []), ...(context.spot === null ? [] : [context.spot])];
  const sparkline = sparklineOf(prices, sparklineWidth, sparklineHeight);
  const atTheMoneyVolatility = atTheMoneyVolatilityOf(rows, context.forward ?? context.spot ?? Number.NaN);
  const direction = change === null || change.amount === 0 ? "flat" : change.amount > 0 ? "up" : "down";
  const figures = [
    ["atTheMoneyVolatility", atTheMoneyVolatility === null ? "—" : formatters.volatility.format(atTheMoneyVolatility)],
    ["forward", context.forward === null ? "—" : formatters.price.format(context.forward)],
    ["daysToExpiry", context.daysToExpiry === null ? "—" : t("client.market.days", { count: context.daysToExpiry })],
  ] as const;
  return (
    <section
      className="underlying-hero"
      aria-label={t("client.market.title", { underlying: context.underlyingSymbol })}
    >
      <div className="underlying-hero-price">
        <span className="underlying-hero-symbol">{context.underlyingSymbol}</span>
        <span className="underlying-hero-spot" data-testid="hero-spot">
          {context.spot === null ? "—" : formatters.price.format(context.spot)}
        </span>
        {change !== null && (
          <span className={`underlying-hero-change underlying-hero-change--${direction}`}>
            {t("client.market.change", {
              amount: formatters.priceChange.format(change.amount),
              ratio: formatters.percentChange.format(change.ratio),
            })}
          </span>
        )}
      </div>
      {sparkline !== "" && (
        <svg
          className={`underlying-hero-sparkline underlying-hero-sparkline--${direction}`}
          viewBox={`0 0 ${sparklineWidth} ${sparklineHeight}`}
          role="img"
          aria-label={t("client.market.sparkline", {
            lowest: formatters.price.format(Math.min(...prices)),
            highest: formatters.price.format(Math.max(...prices)),
          })}
        >
          <path d={sparkline} />
        </svg>
      )}
      <dl className="underlying-hero-figures">
        {figures.map(([name, value]) => (
          <div key={name}>
            <dt>{t(`client.market.${name}`)}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>
      <AtTheMoneyTermStrip underlyingSymbol={context.underlyingSymbol} readTerms={readTerms} />
    </section>
  );
}
