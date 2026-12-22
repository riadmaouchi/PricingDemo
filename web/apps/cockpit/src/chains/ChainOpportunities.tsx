import { arbitragesOf } from "@pricing/desk-kit/chains/crossedMarkets";
import { isSignal, opportunitiesOf } from "@pricing/desk-kit/chains/marketPosition";
import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";

type ChainOpportunitiesProps = {
  rows: StrikeRow[];
  forward: number;
  thresholdInTicks: number;
  isMarketReliable: boolean;
  onSelectStrike: (strike: number) => void;
};

const shownOpportunities = 6;

export function ChainOpportunities({
  rows,
  forward,
  thresholdInTicks,
  isMarketReliable,
  onSelectStrike,
}: Readonly<ChainOpportunitiesProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const opportunities = opportunitiesOf(rows, isMarketReliable, shownOpportunities, forward);
  const signedTicks = new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
    maximumFractionDigits: 1,
    signDisplay: "always",
  });
  return (
    <section className="opportunities" aria-label={t("opportunities.title")}>
      <h3 className="provider-section-title">{t("opportunities.title")}</h3>
      {opportunities.length === 0 ? (
        <p className="panel-hint">{isMarketReliable ? t("opportunities.noMarket") : t("opportunities.unreliable")}</p>
      ) : (
        <ol className="opportunities-list">
          {opportunities.map(({ strike, side, edge }) => (
            <li key={`${side}-${strike}`}>
              <button
                type="button"
                className={`opportunity opportunity--${isSignal(edge, thresholdInTicks) ? edge.action : "near"}`}
                onClick={() => onSelectStrike(strike)}
              >
                <span className="opportunity-option">
                  {formatters.strike.format(strike)} {t(`inspector.${side}`)}
                </span>
                <span className="opportunity-action">
                  {edge.action === "buy" ? "▲" : "▼"} {t(`signal.${edge.action}`)}
                </span>
                <span className="opportunity-edge">
                  {t("opportunities.ticks", { ticks: signedTicks.format(edge.edgeInTicks) })}
                </span>
                <span className="opportunity-price">
                  {formatters.price.format(edge.price)}
                  {Number.isFinite(edge.amount) ? ` × ${formatters.amount.format(edge.amount)}` : ""}
                </span>
              </button>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}

type CrossVenueArbitragesProps = {
  rows: StrikeRow[];
  spotPrice: number;
  venueNames: readonly string[];
  isMarketReliable: boolean;
  onSelectStrike: (strike: number) => void;
};

export function CrossVenueArbitrages({
  rows,
  spotPrice,
  venueNames,
  isMarketReliable,
  onSelectStrike,
}: Readonly<CrossVenueArbitragesProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const arbitrages = arbitragesOf(rows, spotPrice, venueNames, isMarketReliable, shownOpportunities);
  if (arbitrages.length === 0) {
    return null;
  }
  return (
    <section className="arbitrages" aria-label={t("crossed.title")}>
      <header className="side-card-header">
        <h3 className="provider-section-title">{t("crossed.title")}</h3>
        <span className="side-card-count">{arbitrages.length}</span>
      </header>
      <ol className="arbitrage-list">
        {arbitrages.map(({ strike, side, crossed }) => (
          <li key={`arbitrage-${side}-${strike}`}>
            <button type="button" className="arbitrage" onClick={() => onSelectStrike(strike)}>
              <span className="arbitrage-option">
                {formatters.strike.format(strike)} {t(`inspector.${side}`)}
              </span>{" "}
              <span className="arbitrage-net">
                {t("crossed.net", { net: formatters.price.format(crossed.netInDollars) })}
              </span>{" "}
              <span className="arbitrage-leg arbitrage-leg--buy">
                <span className="arbitrage-leg-side">{t("crossed.buyOn", { venue: crossed.buyVenue })}</span>{" "}
                <span className="arbitrage-leg-price">{formatters.price.format(crossed.buyPrice)}</span>
              </span>{" "}
              <span className="arbitrage-arrow" aria-hidden="true">
                →
              </span>
              <span className="arbitrage-leg arbitrage-leg--sell">
                <span className="arbitrage-leg-side">{t("crossed.sellOn", { venue: crossed.sellVenue })}</span>{" "}
                <span className="arbitrage-leg-price">{formatters.price.format(crossed.sellPrice)}</span>
              </span>{" "}
              <span className="arbitrage-size">
                {Number.isFinite(crossed.amount)
                  ? t("crossed.size", { amount: formatters.amount.format(crossed.amount) })
                  : ""}
              </span>
            </button>
          </li>
        ))}
      </ol>
    </section>
  );
}
