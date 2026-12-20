import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { amountOf, type QuoteStreamMessage } from "./quoteStreams";
import { priceScaleOf } from "./scaleOfPrices";
import "./PriceScale.css";

const priceOrNone = (text: string | null) => (text === null ? null : amountOf(text));

export function PriceScale({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const marks = priceScaleOf({
    fair: stream.TheoreticalValue,
    tick: amountOf(stream.TickSize),
    screenBid: priceOrNone(stream.ScreenBid),
    screenAsk: priceOrNone(stream.ScreenAsk),
    myBid: priceOrNone(stream.Bid),
    myAsk: priceOrNone(stream.Ask),
  });
  if (marks.length < 2) {
    return null;
  }
  return (
    <figure className="price-scale" aria-label={t("blotter.priceScale.title")}>
      <div className="price-scale-axis" aria-hidden="true">
        {marks.map((mark) => (
          <span
            key={mark.mark}
            className={`price-scale-mark price-scale-mark--${mark.mark}`}
            style={{ left: `${mark.percent}%` }}
          />
        ))}
      </div>
      <ol className="price-scale-legend">
        {marks.map((mark) => (
          <li key={mark.mark} className={`price-scale-item price-scale-item--${mark.mark}`}>
            <span>{t(`blotter.priceScale.${mark.mark}`)}</span>{" "}
            <span className="price-scale-price">{formatters.price.format(mark.price)}</span>{" "}
            <span className="price-scale-ticks">
              {t("blotter.priceScale.ticks", { ticks: formatters.ticks.format(mark.ticksFromFair) })}
            </span>
          </li>
        ))}
      </ol>
    </figure>
  );
}
