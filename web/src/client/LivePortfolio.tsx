import { BriefcaseIcon } from "lucide-react";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { EmptyState } from "@/components/kit/EmptyState";
import { Button } from "@/components/ui/button";
import { quoteRequestOf } from "../chains/quoteRequests";
import { buildStrikeRows } from "../chains/strikeRows";
import type { TraderBoard } from "../chains/traderBoard";
import { type ChainSelection, useOptionChainStream } from "../chains/useOptionChainStream";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { chainNameOf } from "../i18n/optionNames";
import type { QuotedOptionRequest } from "../quotes/quoteStreams";
import { useQuoteTickets } from "../quotes/quoteTickets";
import { useNow } from "../shell/useNow";
import { ExpiryTimeline } from "./ExpiryTimeline";
import { expiryTimelineOf } from "./expiryStops";
import { PortfolioWhatIf } from "./PortfolioWhatIf";
import { chainsNearExpiryOf, type Portfolio, type PortfolioLine } from "./portfolio";
import { chainKeyOf, dayProfitAndLossOf, liveChainsOf, portfolioValuationOf } from "./portfolioMarks";
import { changeOverADayOf, describeSpotHistory, type SpotHistoryMessage } from "./spotHistory";
import "./LivePortfolio.css";

function ChainFeed({
  underlyingSymbol,
  expiryDate,
  onBoard,
}: Readonly<ChainSelection & { onBoard: (key: string, board: TraderBoard) => void }>) {
  const chain = useMemo(() => ({ underlyingSymbol, expiryDate }), [underlyingSymbol, expiryDate]);
  const { board } = useOptionChainStream(chain);
  useEffect(() => {
    if (board) {
      onBoard(chainKeyOf(chain), board);
    }
  }, [board, chain, onBoard]);
  return null;
}

export function rollingRequestOf(line: PortfolioLine, board: TraderBoard | undefined): QuotedOptionRequest | null {
  const closing = closingRequestOf(line, board);
  if (closing === null) {
    return null;
  }
  const { closes, ...option } = closing;
  return { ...option, rolls: { side: line.netContracts > 0 ? "Buy" : "Sell", contracts: Math.abs(line.netContracts) } };
}

export function closingRequestOf(line: PortfolioLine, board: TraderBoard | undefined): QuotedOptionRequest | null {
  if (!board || line.isExpired || line.netContracts === 0) {
    return null;
  }
  const request = quoteRequestOf(board, buildStrikeRows(board), line.strike, line.right === "Put" ? "put" : "call");
  return (
    request && {
      ...request,
      closes: { side: line.netContracts > 0 ? "Sell" : "Buy", contracts: Math.abs(line.netContracts) },
    }
  );
}

const signOf = (amount: number) => (amount > 0 ? "positive" : amount < 0 ? "negative" : "flat");

type LivePortfolioProps = {
  portfolio: Portfolio;
  onTrade?: (() => void) | undefined;
  onShowChain?: ((chain: ChainSelection) => void) | undefined;
  readSpotHistory?: (underlyingSymbol: string) => Promise<SpotHistoryMessage>;
};

const spotMovesRefreshInMilliseconds = 60_000;

function useSpotMovesOverADay(
  underlyingSymbols: readonly string[],
  readSpotHistory: (underlyingSymbol: string) => Promise<SpotHistoryMessage>,
): ReadonlyMap<string, number> {
  const [moves, setMoves] = useState<ReadonlyMap<string, number>>(new Map());
  const read = useRef(readSpotHistory);
  read.current = readSpotHistory;
  const key = underlyingSymbols.join(",");
  useEffect(() => {
    let isCurrent = true;
    const refresh = () => {
      const symbols = key === "" ? [] : key.split(",");
      void Promise.all(
        symbols.map((symbol) =>
          read
            .current(symbol)
            .then(
              (history) =>
                [
                  symbol,
                  history.Spot === null ? null : changeOverADayOf(history.Spot, history.PriceADayBefore),
                ] as const,
            )
            .catch(() => [symbol, null] as const),
        ),
      ).then((changes) => {
        if (isCurrent) {
          setMoves(
            new Map(changes.flatMap(([symbol, change]) => (change === null ? [] : [[symbol, change.amount] as const]))),
          );
        }
      });
    };
    refresh();
    const timer = setInterval(refresh, spotMovesRefreshInMilliseconds);
    return () => {
      isCurrent = false;
      clearInterval(timer);
    };
  }, [key]);
  return moves;
}

export function LivePortfolio({
  portfolio,
  onTrade,
  onShowChain,
  readSpotHistory = describeSpotHistory,
}: Readonly<LivePortfolioProps>) {
  const { t } = useTranslation();
  const { open } = useQuoteTickets();
  const formatters = useDeskFormatters();
  const [boards, setBoards] = useState<ReadonlyMap<string, TraderBoard>>(new Map());
  const keepBoard = useCallback(
    (key: string, board: TraderBoard) =>
      setBoards((current) => (current.get(key) === board ? current : new Map(current).set(key, board))),
    [],
  );
  const valuation = portfolioValuationOf(portfolio, boards);
  const heldUnderlyings = [
    ...new Set(portfolio.lines.filter((line) => !line.isExpired).map((line) => line.underlyingSymbol)),
  ].sort();
  const spotMoves = useSpotMovesOverADay(heldUnderlyings, readSpotHistory);
  const dayProfitAndLoss = dayProfitAndLossOf(valuation, (symbol) => spotMoves.get(symbol) ?? null);
  const now = useNow(60_000);
  const nearExpiry = chainsNearExpiryOf(portfolio, now);
  const warnedChains = useRef(new Set<string>());
  const expiryWarningOf = (chain: (typeof nearExpiry)[number]) =>
    t("client.portfolio.nearExpiry", {
      count: chain.positions,
      chain: chainNameOf(chain.underlyingSymbol, chain.expiryDate, formatters),
      hours: chain.hoursLeft,
    });
  useEffect(() => {
    for (const chain of nearExpiry) {
      const key = chainKeyOf(chain);
      if (!warnedChains.current.has(key)) {
        warnedChains.current.add(key);
        toast.warning(expiryWarningOf(chain));
      }
    }
  });
  const amount = (value: number | null) => (value === null ? "—" : formatters.price.format(value));
  const greek = (value: number | null) => (value === null ? "—" : formatters.greek.format(value));
  return (
    <section className="own-portfolio" aria-label={t("trades.portfolio.title")}>
      <h2 className="panel-title">{t("trades.portfolio.title")}</h2>
      {liveChainsOf(portfolio).map((chain) => (
        <ChainFeed
          key={chainKeyOf(chain)}
          underlyingSymbol={chain.underlyingSymbol}
          expiryDate={chain.expiryDate}
          onBoard={keepBoard}
        />
      ))}
      {portfolio.lines.length === 0 ? (
        <EmptyState
          icon={<BriefcaseIcon size={18} />}
          title={t("trades.portfolio.empty")}
          hint={t("client.activity.portfolioHint")}
          action={
            onTrade && (
              <Button size="sm" onClick={onTrade}>
                {t("client.activity.tradeAnOption")}
              </Button>
            )
          }
        />
      ) : (
        <>
          <dl className="portfolio-figures">
            <div>
              <dt>{t("client.portfolio.value")}</dt>
              <dd>{amount(valuation.value)}</dd>
            </div>
            <div title={t("client.portfolio.profitHint")}>
              <dt>{t("client.portfolio.profitAndLoss")}</dt>
              <dd
                className={
                  valuation.profitAndLoss === null ? undefined : `portfolio-figure--${signOf(valuation.profitAndLoss)}`
                }
              >
                {valuation.profitAndLoss === null
                  ? "—"
                  : `${valuation.profitAndLoss > 0 ? "+" : ""}${formatters.price.format(valuation.profitAndLoss)}`}
              </dd>
            </div>
            <div title={t("client.portfolio.dayHint")}>
              <dt>{t("client.portfolio.day")}</dt>
              <dd className={dayProfitAndLoss === null ? undefined : `portfolio-figure--${signOf(dayProfitAndLoss)}`}>
                {dayProfitAndLoss === null
                  ? "—"
                  : `${dayProfitAndLoss > 0 ? "+" : ""}${formatters.price.format(dayProfitAndLoss)}`}
              </dd>
            </div>
            <div>
              <dt>{t("client.portfolio.dollarDelta")}</dt>
              <dd>{amount(valuation.dollarDelta)}</dd>
            </div>
            <div>
              <dt>{t("client.portfolio.vega")}</dt>
              <dd>{amount(valuation.vegaPerVolatilityPoint)}</dd>
            </div>
          </dl>
          {nearExpiry.length > 0 && (
            <ul className="portfolio-expiry-warnings" aria-label={t("client.portfolio.nearExpiryTitle")}>
              {nearExpiry.map((chain) => (
                <li key={chainKeyOf(chain)}>{expiryWarningOf(chain)}</li>
              ))}
            </ul>
          )}
          <ExpiryTimeline stops={expiryTimelineOf(valuation.lines, now)} />
          <PortfolioWhatIf valuation={valuation} />
          {valuation.profitAndLoss === null && valuation.lines.some((line) => line.isExpired) && (
            <p className="panel-hint">{t("client.portfolio.expiredHint")}</p>
          )}
          <table className="own-trades-table">
            <caption className="sr-only">{t("trades.portfolio.title")}</caption>
            <thead>
              <tr>
                <th scope="col">{t("trades.portfolio.option")}</th>
                <th scope="col">{t("trades.portfolio.contracts")}</th>
                <th scope="col">{t("client.portfolio.mark")}</th>
                <th scope="col">{t("client.portfolio.markValue")}</th>
                <th scope="col">{t("client.portfolio.delta")}</th>
                <th scope="col">{t("trades.portfolio.state")}</th>
                <th scope="col">
                  <span className="sr-only">{t("client.portfolio.actions")}</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {valuation.lines.map((line) => (
                <tr key={line.optionId} className={line.isExpired ? "own-trade own-trade--expired" : "own-trade"}>
                  <td>
                    {chainNameOf(line.underlyingSymbol, line.expiryDate, formatters)}{" "}
                    {formatters.strike.format(line.strike)}{" "}
                    {t(`trades.rights.${line.right === "Put" ? "Put" : "Call"}`)}
                  </td>
                  <td className="font-mono">
                    {line.netContracts > 0 ? "+" : "−"}
                    {formatters.amount.format(Math.abs(line.netContracts))}
                  </td>
                  <td className="font-mono">
                    {line.mark === null ? (
                      <span className="portfolio-waiting">{line.isExpired ? "—" : t("client.portfolio.waiting")}</span>
                    ) : (
                      <>
                        {formatters.price.format(line.mark)}
                        {line.markSource === "theoretical" && (
                          <span className="portfolio-mark-source"> {t("client.portfolio.theoretical")}</span>
                        )}
                      </>
                    )}
                  </td>
                  <td className="font-mono">{amount(line.value)}</td>
                  <td className="font-mono">{greek(line.delta)}</td>
                  <td>{t(line.isExpired ? "trades.portfolio.expired" : "trades.portfolio.live")}</td>
                  <td>
                    {onShowChain && closingRequestOf(line, boards.get(chainKeyOf(line))) && (
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => {
                          const request = closingRequestOf(line, boards.get(chainKeyOf(line)));
                          if (request) {
                            open(request);
                            onShowChain({ underlyingSymbol: line.underlyingSymbol, expiryDate: line.expiryDate });
                          }
                        }}
                      >
                        {t("client.portfolio.close")}
                      </Button>
                    )}
                    {onShowChain && rollingRequestOf(line, boards.get(chainKeyOf(line))) && (
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => {
                          const request = rollingRequestOf(line, boards.get(chainKeyOf(line)));
                          if (request) {
                            open(request);
                            onShowChain({ underlyingSymbol: line.underlyingSymbol, expiryDate: line.expiryDate });
                          }
                        }}
                      >
                        {t("client.portfolio.roll")}
                      </Button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {portfolio.trades > 0 && (
        <p className="panel-hint">
          {t("trades.portfolio.premium", { trades: portfolio.trades })}{" "}
          {formatters.price.format(portfolio.netPremiumPaid)}
        </p>
      )}
    </section>
  );
}
