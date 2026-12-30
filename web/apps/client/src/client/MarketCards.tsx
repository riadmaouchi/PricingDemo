import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { addMarketMessages } from "../i18n/marketMessages";
import {
  atTheMoneyTermsOf,
  describeAtTheMoneyTerms,
  expectedMoveOf,
  termNearestAWeekOf,
  useAtTheMoneyTerms,
} from "./atTheMoneyTerms";
import { PriceAlertsPanel } from "./PriceAlertsPanel";
import { changeOverADayOf, describeSpotHistory, sparklineOf, useSpotHistory } from "./spotHistory";
import "./MarketCards.css";

addMarketMessages();

export const marketCardsPath = "/api/instruments/underlyings?limit=12";

const sparklineWidth = 120;
const sparklineHeight = 32;

type MarketCardProps = {
  underlyingSymbol: string;
  onOpen: (underlyingSymbol: string) => void;
  readSpotHistory: typeof describeSpotHistory;
  readTerms: typeof describeAtTheMoneyTerms;
};

function MarketCard({ underlyingSymbol, onOpen, readSpotHistory, readTerms }: Readonly<MarketCardProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const history = useSpotHistory(underlyingSymbol, readSpotHistory).data;
  const terms = useAtTheMoneyTerms(underlyingSymbol, readTerms).data;
  const term = termNearestAWeekOf(atTheMoneyTermsOf(terms ?? []));
  const spot = history?.Spot ?? history?.Prices.at(-1) ?? null;
  const change = spot === null ? null : changeOverADayOf(spot, history?.PriceADayBefore);
  const direction = change === null || change.amount === 0 ? "flat" : change.amount > 0 ? "up" : "down";
  const sparkline = sparklineOf(
    [...(history?.Prices ?? []), ...(spot === null ? [] : [spot])],
    sparklineWidth,
    sparklineHeight,
  );
  return (
    <li>
      <button type="button" className="market-card" onClick={() => onOpen(underlyingSymbol)}>
        <span className="market-card-symbol">{underlyingSymbol}</span>
        <span className="market-card-spot">{spot === null ? "—" : formatters.price.format(spot)}</span>
        <span className={`market-card-change market-card-change--${direction}`}>
          {change === null ? t("client.markets.noChange") : formatters.percentChange.format(change.ratio)}
        </span>
        {sparkline !== "" && (
          <svg
            className={`market-card-sparkline market-card-sparkline--${direction}`}
            viewBox={`0 0 ${sparklineWidth} ${sparklineHeight}`}
            preserveAspectRatio="none"
            aria-hidden="true"
          >
            <path d={sparkline} />
          </svg>
        )}
        <span className="market-card-figure">
          <span className="market-card-label">{t("marketFigures.volatility")}</span>
          {term === null ? "—" : formatters.volatility.format(term.volatility)}
        </span>
        <span className="market-card-figure">
          <span className="market-card-label">{t("marketFigures.expectedMove")}</span>
          {term === null
            ? "—"
            : t("marketFigures.within", {
                move: formatters.volatility.format(expectedMoveOf(term)),
                count: term.days,
              })}
        </span>
        <span className="sr-only">{t("client.markets.open", { underlying: underlyingSymbol })}</span>
      </button>
    </li>
  );
}

type MarketCardsProps = {
  onOpen: (underlyingSymbol: string) => void;
  readUnderlyings?: () => Promise<string[]>;
  readSpotHistory?: typeof describeSpotHistory;
  readTerms?: typeof describeAtTheMoneyTerms;
};

export function MarketCards({
  onOpen,
  readUnderlyings = () => readFromGateway<string[]>(marketCardsPath),
  readSpotHistory = describeSpotHistory,
  readTerms = describeAtTheMoneyTerms,
}: Readonly<MarketCardsProps>) {
  const { t } = useTranslation();
  const underlyings = useQuery({ queryKey: ["market-cards"], queryFn: readUnderlyings, staleTime: 60_000 });
  return (
    <>
      <section className="market-cards" aria-label={t("client.markets.title")}>
        <h2 className="panel-title">{t("client.markets.title")}</h2>
        <ul className="market-cards-list">
          {(underlyings.data ?? []).map((underlyingSymbol) => (
            <MarketCard
              key={underlyingSymbol}
              underlyingSymbol={underlyingSymbol}
              onOpen={onOpen}
              readSpotHistory={readSpotHistory}
              readTerms={readTerms}
            />
          ))}
        </ul>
        <p className="market-cards-hint">{t("marketFigures.expectedMoveHint")}</p>
      </section>
      {underlyings.data && underlyings.data.length > 0 && (
        <PriceAlertsPanel underlyings={underlyings.data} readSpotHistory={readSpotHistory} />
      )}
    </>
  );
}
