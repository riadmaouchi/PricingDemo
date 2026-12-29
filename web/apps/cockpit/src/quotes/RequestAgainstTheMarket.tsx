import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import {
  amountOf,
  pricedLegsOf,
  type QuoteStreamMessage,
  tradeAgainstScreenMidOf,
} from "@pricing/desk-kit/quotes/quoteStreams";
import { priceAgainstTheMarketOf } from "@pricing/desk-kit/quotes/requestInbox";
import { useTranslation } from "react-i18next";
import { inputSourceOf } from "../chains/pricingParameters";

export function TradeAgainstScreenMid({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const difference = tradeAgainstScreenMidOf(stream);
  if (difference === null || stream.ScreenMidAtTrade === null) {
    return null;
  }
  const deskEdge = stream.TradeSide === "Sell" ? -difference : difference;
  return (
    <p className="request-trade-against-mid" data-sign={Math.sign(deskEdge)}>
      {t("blotter.tradeAgainstScreenMid", {
        mid: formatters.price.format(amountOf(stream.ScreenMidAtTrade)),
        edge: `${deskEdge > 0 ? "+" : ""}${formatters.price.format(deskEdge)}`,
      })}
    </p>
  );
}

export function PricedWith({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const legs = pricedLegsOf(stream);
  if (legs.length === 0) {
    return null;
  }
  return (
    <section className="request-priced-with" aria-label={t("blotter.pricedWith")}>
      <h4 className="provider-section-title">{t("blotter.pricedWith")}</h4>
      <table className="request-priced-with-table">
        <thead>
          <tr>
            <th scope="col">{t("blotter.pricedOption")}</th>
            <th scope="col">{t("blotter.theoretical")}</th>
            <th scope="col">{t("blotter.pricedScreen")}</th>
            <th scope="col">{t("blotter.pricedVolatility")}</th>
            <th scope="col">{t("board.forward")}</th>
          </tr>
        </thead>
        <tbody>
          {legs.map((leg) => (
            <tr key={leg.optionId} data-testid="priced-leg">
              <th scope="row">{leg.label}</th>
              <td>{formatters.price.format(leg.theoreticalValue)}</td>
              <td>
                {leg.screenBid === null ? "—" : formatters.price.format(leg.screenBid)} /{" "}
                {leg.screenAsk === null ? "—" : formatters.price.format(leg.screenAsk)}
              </td>
              <td>
                {formatters.volatility.format(leg.modelVolatility)}{" "}
                <span className="pricing-parameters-source">
                  {t(`parameters.sources.${inputSourceOf(leg.volatilitySource)}`, { count: 0 })}
                </span>
              </td>
              <td>
                {formatters.price.format(leg.forward)}{" "}
                <span className="pricing-parameters-source">
                  {t(`parameters.sources.${inputSourceOf(leg.carrySource)}`, { count: 0 })}
                </span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="pricing-parameters-author">
        {t("blotter.pricedParameters", { version: legs[0]?.parametersVersion ?? 0 })}
      </p>
      <TradeAgainstScreenMid stream={stream} />
    </section>
  );
}

function ticksOf(value: number | null, format: (value: number) => string) {
  return value === null ? "—" : format(value);
}

export function EdgeInTicks({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const formatters = useDeskFormatters();
  const against = priceAgainstTheMarketOf(stream);
  const format = (value: number) => formatters.ticks.format(value);
  return (
    <span className="blotter-edge">
      {ticksOf(against.bidEdgeInTicks, format)} / {ticksOf(against.askEdgeInTicks, format)}
    </span>
  );
}

export function AgainstTheMarket({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const against = priceAgainstTheMarketOf(stream);
  const ticks = (value: number | null) =>
    value === null ? "—" : t("blotter.ticks", { value: formatters.ticks.format(value) });
  return (
    <section className="against-the-market" aria-label={t("blotter.againstTheMarket")}>
      <h3 className="against-the-market-title">{t("blotter.againstTheMarket")}</h3>
      <dl className="against-the-market-grid">
        <dt>{t("blotter.edgeToFair")}</dt>
        <dd>
          {t("blotter.bid")} {ticks(against.bidEdgeInTicks)} · {t("blotter.ask")} {ticks(against.askEdgeInTicks)}
        </dd>
        <dt title={t("blotter.betterThanTheScreen")}>{t("blotter.againstTheScreen")}</dt>
        <dd>
          {t("blotter.bid")} {ticks(against.bidAgainstScreenInTicks)} · {t("blotter.ask")}{" "}
          {ticks(against.askAgainstScreenInTicks)}
        </dd>
      </dl>
      {against.isThroughTheMarket && (
        <p className="quote-notice" role="alert">
          {t("blotter.throughTheMarket")}
        </p>
      )}
    </section>
  );
}
