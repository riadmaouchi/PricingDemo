import { BriefcaseIcon } from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { Button } from "@/components/ui/button";
import type { TraderBoard } from "../chains/traderBoard";
import { type ChainSelection, useOptionChainStream } from "../chains/useOptionChainStream";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { chainNameOf } from "../i18n/optionNames";
import { PortfolioWhatIf } from "./PortfolioWhatIf";
import type { Portfolio } from "./portfolio";
import { chainKeyOf, liveChainsOf, portfolioValuationOf } from "./portfolioMarks";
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

const signOf = (amount: number) => (amount > 0 ? "positive" : amount < 0 ? "negative" : "flat");

export function LivePortfolio({
  portfolio,
  onTrade,
}: Readonly<{ portfolio: Portfolio; onTrade?: (() => void) | undefined }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [boards, setBoards] = useState<ReadonlyMap<string, TraderBoard>>(new Map());
  const keepBoard = useCallback(
    (key: string, board: TraderBoard) =>
      setBoards((current) => (current.get(key) === board ? current : new Map(current).set(key, board))),
    [],
  );
  const valuation = portfolioValuationOf(portfolio, boards);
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
            <div>
              <dt>{t("client.portfolio.dollarDelta")}</dt>
              <dd>{amount(valuation.dollarDelta)}</dd>
            </div>
            <div>
              <dt>{t("client.portfolio.vega")}</dt>
              <dd>{amount(valuation.vegaPerVolatilityPoint)}</dd>
            </div>
          </dl>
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
