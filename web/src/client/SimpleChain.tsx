import { lazy, Suspense, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import type { ChainSide } from "../chains/ChainGrid";
import { quoteRequestOf } from "../chains/quoteRequests";
import { buildStrikeRows, isBoardFrozenAt, type StrikeRow } from "../chains/strikeRows";
import type { TraderBoard } from "../chains/traderBoard";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { useQuoteTickets } from "../quotes/quoteTickets";
import { quotesTheScreen, shownPrice, shownVolatility, strikesAroundTheMoney } from "./chainStrikes";
import { marketContextOf } from "./marketContext";
import "./SimpleChain.css";

const QuoteTicket = lazy(() => import("../quotes/QuoteTicket").then((module) => ({ default: module.QuoteTicket })));

function MarketContextStrip({ board, now }: Readonly<{ board: TraderBoard; now: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const context = marketContextOf(board, now);
  const figures = [
    ["spot", context.spot === null ? "—" : formatters.price.format(context.spot)],
    ["forward", context.forward === null ? "—" : formatters.price.format(context.forward)],
    ["volatility", context.volatility === null ? "—" : formatters.volatility.format(context.volatility)],
    ["daysToExpiry", context.daysToExpiry === null ? "—" : t("client.market.days", { count: context.daysToExpiry })],
  ] as const;
  return (
    <dl className="market-context" aria-label={t("client.market.title", { underlying: context.underlyingSymbol })}>
      {figures.map(([name, value]) => (
        <div key={name}>
          <dt>{t(`client.market.${name}`)}</dt>
          <dd>{value}</dd>
        </div>
      ))}
    </dl>
  );
}

export function SimpleChain({
  board,
  now,
  canRequestPrices,
}: Readonly<{ board: TraderBoard | null; now: number; canRequestPrices: boolean }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { open } = useQuoteTickets();
  const [showsEveryStrike, setShowsEveryStrike] = useState(false);
  const [showsGreeks, setShowsGreeks] = useState(false);
  const rows = useMemo(() => (board ? buildStrikeRows(board) : []), [board]);
  if (!board) {
    return <p className="panel-hint">{t("client.chain.waiting")}</p>;
  }
  const reference = Number.isFinite(board.Forward) ? board.Forward : board.SpotPrice;
  const shown = showsEveryStrike ? rows : strikesAroundTheMoney(rows, reference);
  const isReliable = !board.IsSpotStale && !board.IsExpired && !isBoardFrozenAt(board, now);
  const isIndicative = !quotesTheScreen(rows);
  const priceMeasures = isIndicative ? (["TheoreticalValue"] as const) : (["BidPrice", "AskPrice"] as const);
  const volatilityMeasure = isIndicative ? "ModelVolatility" : "MidImpliedVolatility";
  const price = (row: StrikeRow, side: ChainSide, measure: "BidPrice" | "AskPrice" | "TheoreticalValue") => {
    const value = shownPrice((side === "call" ? row.call : row.put)?.[measure]);
    const text = value === null ? "—" : formatters.price.format(value);
    if (!canRequestPrices || !isReliable) {
      return text;
    }
    const request = quoteRequestOf(board, rows, row.strike, side);
    return (
      <button
        type="button"
        className="simple-chain-price"
        disabled={request === null}
        aria-label={t("client.chain.requestPrice", {
          strike: formatters.strike.format(row.strike),
          right: t(side === "call" ? "inspector.call" : "inspector.put"),
        })}
        onClick={() => request && open(request)}
      >
        {text}
      </button>
    );
  };
  const greek = (row: StrikeRow, side: ChainSide, measure: "Delta" | "Theta") => {
    const value = (side === "call" ? row.call : row.put)?.[measure];
    return value === undefined || !Number.isFinite(value) ? "—" : formatters.greek.format(value);
  };
  const volatility = (row: StrikeRow, side: ChainSide) => {
    const value = shownVolatility((side === "call" ? row.call : row.put)?.[volatilityMeasure]);
    return value === null ? "—" : formatters.volatility.format(value);
  };
  return (
    <section className="simple-chain" aria-label={t("client.chain.title", { underlying: board.UnderlyingSymbol })}>
      <header className="simple-chain-header">
        <h2 className="panel-title">
          {t("client.chain.title", { underlying: board.UnderlyingSymbol })} · {formatters.price.format(board.SpotPrice)}
        </h2>
        {!isReliable && <output className="panel-hint">{t("client.chain.unreliable")}</output>}
        {isIndicative && <output className="panel-hint">{t("client.chain.indicativeHint")}</output>}
        <MarketContextStrip board={board} now={now} />
        <Button
          variant="outline"
          size="sm"
          aria-pressed={showsGreeks}
          onClick={() => setShowsGreeks((shows) => !shows)}
        >
          {t("client.chain.greeks")}
        </Button>
        <Button
          variant="outline"
          size="sm"
          aria-pressed={showsEveryStrike}
          onClick={() => setShowsEveryStrike((shows) => !shows)}
        >
          {t(showsEveryStrike ? "client.chain.aroundTheMoney" : "client.chain.everyStrike")}
        </Button>
      </header>
      <table className="simple-chain-table">
        <caption className="sr-only">{t("client.chain.title", { underlying: board.UnderlyingSymbol })}</caption>
        <thead>
          <tr>
            {showsGreeks && <th scope="col">{t("client.chain.callTheta")}</th>}
            {showsGreeks && <th scope="col">{t("client.chain.callDelta")}</th>}
            <th scope="col">{t(isIndicative ? "client.chain.callModelVolatility" : "client.chain.callVolatility")}</th>
            {priceMeasures.map((measure) => (
              <th key={measure} scope="col">
                {t(`client.chain.call${measure}`)}
              </th>
            ))}
            <th scope="col">{t("client.chain.strike")}</th>
            {priceMeasures.map((measure) => (
              <th key={measure} scope="col">
                {t(`client.chain.put${measure}`)}
              </th>
            ))}
            <th scope="col">{t(isIndicative ? "client.chain.putModelVolatility" : "client.chain.putVolatility")}</th>
            {showsGreeks && <th scope="col">{t("client.chain.putDelta")}</th>}
            {showsGreeks && <th scope="col">{t("client.chain.putTheta")}</th>}
          </tr>
        </thead>
        <tbody>
          {shown.map((row) => (
            <tr
              key={row.strike}
              className={row.moneyness === "at-the-money" ? "simple-chain-row--at-the-money" : undefined}
            >
              {showsGreeks && <td className="simple-chain-greek">{greek(row, "call", "Theta")}</td>}
              {showsGreeks && <td className="simple-chain-greek">{greek(row, "call", "Delta")}</td>}
              <td className="simple-chain-volatility">{volatility(row, "call")}</td>
              {priceMeasures.map((measure) => (
                <td key={measure}>{price(row, "call", measure)}</td>
              ))}
              <th scope="row">{formatters.strike.format(row.strike)}</th>
              {priceMeasures.map((measure) => (
                <td key={measure}>{price(row, "put", measure)}</td>
              ))}
              <td className="simple-chain-volatility">{volatility(row, "put")}</td>
              {showsGreeks && <td className="simple-chain-greek">{greek(row, "put", "Delta")}</td>}
              {showsGreeks && <td className="simple-chain-greek">{greek(row, "put", "Theta")}</td>}
            </tr>
          ))}
        </tbody>
      </table>
      {canRequestPrices && (
        <Suspense fallback={null}>
          <QuoteTicket board={board} />
        </Suspense>
      )}
    </section>
  );
}
