import type { ChainSide } from "@pricing/desk-kit/chains/ChainGrid";
import { MarketHours } from "@pricing/desk-kit/chains/MarketHours";
import { quoteRequestOf } from "@pricing/desk-kit/chains/quoteRequests";
import { buildStrikeRows, isBoardFrozenAt, marketMidOf, type StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { Fragment, lazy, type ReactNode, Suspense, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import {
  type DeltaBand,
  deltaBands,
  moneyLineIndexOf,
  quotesTheScreen,
  type ShownSides,
  shownPrice,
  shownVolatility,
  sidesShownAtFirst,
  strikesAroundTheMoney,
  withinDeltaBand,
} from "./chainStrikes";
import "./SimpleChain.css";
import { UnderlyingHero } from "./UnderlyingHero";

const ClientParentOrders = lazy(() =>
  import("./ClientParentOrders").then((module) => ({ default: module.ClientParentOrders })),
);
const ParentOrderTicket = lazy(() =>
  import("./ParentOrderTicket").then((module) => ({ default: module.ParentOrderTicket })),
);
const QuoteTicket = lazy(() =>
  import("@pricing/desk-kit/quotes/QuoteTicket").then((module) => ({ default: module.QuoteTicket })),
);

function TicketSheet({ children }: Readonly<{ children: ReactNode }>) {
  const { t } = useTranslation();
  const { ticket } = useQuoteTickets();
  const [isCollapsed, setIsCollapsed] = useState(false);
  if (!ticket) {
    return children;
  }
  return (
    <div className="simple-chain-ticket" data-collapsed={isCollapsed}>
      <button
        type="button"
        className="simple-chain-ticket-handle"
        aria-expanded={!isCollapsed}
        onClick={() => setIsCollapsed((collapsed) => !collapsed)}
      >
        {t(isCollapsed ? "client.chain.showTicket" : "client.chain.hideTicket")}
      </button>
      <div className="simple-chain-ticket-body">{children}</div>
    </div>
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
  const [deltaBand, setDeltaBand] = useState<DeltaBand>("all");
  const [sides, setSides] = useState<ShownSides>(sidesShownAtFirst);
  const rows = useMemo(() => (board ? buildStrikeRows(board) : []), [board]);
  if (!board) {
    return <p className="panel-hint">{t("client.chain.waiting")}</p>;
  }
  const reference = Number.isFinite(board.Forward) ? board.Forward : board.SpotPrice;
  const shown = withinDeltaBand(showsEveryStrike ? rows : strikesAroundTheMoney(rows, reference), deltaBand);
  const isReliable = !board.IsSpotStale && !board.IsExpired && !isBoardFrozenAt(board, now);
  const isIndicative = !quotesTheScreen(rows);
  const priceMeasures = isIndicative
    ? (["TheoreticalValue"] as const)
    : (["BidPrice", "MarkPrice", "AskPrice"] as const);
  const volatilityMeasure = isIndicative ? "ModelVolatility" : "MidImpliedVolatility";
  const price = (
    row: StrikeRow,
    side: ChainSide,
    measure: "BidPrice" | "MarkPrice" | "AskPrice" | "TheoreticalValue",
  ) => {
    const values = side === "call" ? row.call : row.put;
    const value = shownPrice(measure === "MarkPrice" ? (values ? marketMidOf(values) : undefined) : values?.[measure]);
    const text = value === null ? "—" : formatters.price.format(value);
    if (!canRequestPrices || !isReliable || measure === "MarkPrice") {
      return text;
    }
    const request = quoteRequestOf(board, rows, row.strike, side);
    return (
      <button
        type="button"
        className="simple-chain-price"
        disabled={request === null}
        aria-label={t("client.chain.requestPrice", {
          price: text,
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
  const showsCalls = sides !== "put";
  const showsPuts = sides !== "call";
  const columnCount =
    1 +
    (showsCalls ? priceMeasures.length + 1 + (showsGreeks ? 2 : 0) : 0) +
    (showsPuts ? priceMeasures.length + 1 + (showsGreeks ? 2 : 0) : 0);
  const isPriced = (row: StrikeRow) =>
    priceMeasures.some(
      (measure) =>
        measure !== "MarkPrice" &&
        ((showsCalls && shownPrice(row.call?.[measure]) !== null) ||
          (showsPuts && shownPrice(row.put?.[measure]) !== null)),
    );
  const moneyLineIndex = moneyLineIndexOf(shown, reference);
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
        {!isReliable && (
          <MarketHours underlyingSymbol={board.UnderlyingSymbol} now={now} className="panel-hint">
            <output className="panel-hint">{t("client.chain.unreliable")}</output>
          </MarketHours>
        )}
        {isIndicative && <output className="panel-hint">{t("client.chain.indicativeHint")}</output>}
        <UnderlyingHero board={board} rows={rows} now={now} />
        <label className="simple-chain-delta-band">
          {t("client.chain.deltaBand")}
          <select value={deltaBand} onChange={(event) => setDeltaBand(event.target.value as DeltaBand)}>
            {(Object.keys(deltaBands) as DeltaBand[]).map((band) => (
              <option key={band} value={band}>
                {t(`client.chain.deltaBands.${band}`)}
              </option>
            ))}
          </select>
        </label>
        <fieldset className="simple-chain-sides" aria-label={t("client.chain.sides")}>
          {(["both", "call", "put"] as const).map((choice) => (
            <Button
              key={choice}
              type="button"
              variant={sides === choice ? "secondary" : "outline"}
              size="sm"
              aria-pressed={sides === choice}
              onClick={() => setSides(choice)}
            >
              {t(`client.chain.sideChoices.${choice}`)}
            </Button>
          ))}
        </fieldset>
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
            {showsCalls && showsGreeks && <th scope="col">{t("client.chain.callTheta")}</th>}
            {showsCalls && showsGreeks && <th scope="col">{t("client.chain.callDelta")}</th>}
            {showsCalls && (
              <th scope="col">
                {t(isIndicative ? "client.chain.callModelVolatility" : "client.chain.callVolatility")}
              </th>
            )}
            {showsCalls &&
              priceMeasures.map((measure) => (
                <th key={measure} scope="col">
                  {t(`client.chain.call${measure}`)}
                </th>
              ))}
            <th scope="col">{t("client.chain.strike")}</th>
            {showsPuts &&
              priceMeasures.map((measure) => (
                <th key={measure} scope="col">
                  {t(`client.chain.put${measure}`)}
                </th>
              ))}
            {showsPuts && (
              <th scope="col">{t(isIndicative ? "client.chain.putModelVolatility" : "client.chain.putVolatility")}</th>
            )}
            {showsPuts && showsGreeks && <th scope="col">{t("client.chain.putDelta")}</th>}
            {showsPuts && showsGreeks && <th scope="col">{t("client.chain.putTheta")}</th>}
          </tr>
        </thead>
        <tbody>
          {shown.map((row, index) => (
            <Fragment key={row.strike}>
              {index === moneyLineIndex && (
                <tr className="simple-chain-money-line">
                  <td colSpan={columnCount}>
                    {t("client.chain.moneyLine", { forward: formatters.price.format(reference) })}
                  </td>
                </tr>
              )}
              {isPriced(row) ? (
                <tr className={row.moneyness === "at-the-money" ? "simple-chain-row--at-the-money" : undefined}>
                  {showsCalls && showsGreeks && <td className="simple-chain-greek">{greek(row, "call", "Theta")}</td>}
                  {showsCalls && showsGreeks && <td className="simple-chain-greek">{greek(row, "call", "Delta")}</td>}
                  {showsCalls && <td className="simple-chain-volatility">{volatility(row, "call")}</td>}
                  {showsCalls && priceMeasures.map((measure) => <td key={measure}>{price(row, "call", measure)}</td>)}
                  <th scope="row">{formatters.strike.format(row.strike)}</th>
                  {showsPuts && priceMeasures.map((measure) => <td key={measure}>{price(row, "put", measure)}</td>)}
                  {showsPuts && <td className="simple-chain-volatility">{volatility(row, "put")}</td>}
                  {showsPuts && showsGreeks && <td className="simple-chain-greek">{greek(row, "put", "Delta")}</td>}
                  {showsPuts && showsGreeks && <td className="simple-chain-greek">{greek(row, "put", "Theta")}</td>}
                </tr>
              ) : (
                <tr className="simple-chain-row--unpriced">
                  <th scope="row">{formatters.strike.format(row.strike)}</th>
                  <td colSpan={columnCount - 1}>{t("client.chain.noPriceNow")}</td>
                </tr>
              )}
            </Fragment>
          ))}
        </tbody>
      </table>
      {canRequestPrices && (
        <TicketSheet>
          <Suspense fallback={null}>
            <QuoteTicket board={board} />
            <ParentOrderTicket />
          </Suspense>
        </TicketSheet>
      )}
      {canRequestPrices && (
        <Suspense fallback={null}>
          <ClientParentOrders />
        </Suspense>
      )}
    </section>
  );
}
