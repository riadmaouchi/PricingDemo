import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { type ChainSelection, useOptionChainStream } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { type DeskPosition, deskGreeksOf, groupedByChain, isExpiredPosition } from "./positionMarks";
import { bookLadderOf } from "./riskLadder";
import { gridVolatilityMovesInPoints } from "./whatIfScenario";
import "./BookRiskLadder.css";

function ChainFeed({
  underlyingSymbol,
  expiryDate,
  onBoard,
}: Readonly<ChainSelection & { onBoard: (expiryDate: string, board: TraderBoard) => void }>) {
  const chain = useMemo(() => ({ underlyingSymbol, expiryDate }), [underlyingSymbol, expiryDate]);
  const { board } = useOptionChainStream(chain);
  useEffect(() => {
    if (board) {
      onBoard(expiryDate, board);
    }
  }, [board, expiryDate, onBoard]);
  return null;
}

type BookRiskLadderProps = { underlyingSymbol: string; positions: readonly DeskPosition[]; now: number };

export function BookRiskLadder({ underlyingSymbol, positions, now }: Readonly<BookRiskLadderProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [boards, setBoards] = useState<Record<string, TraderBoard>>({});
  const [volatilityMove, setVolatilityMove] = useState(0);
  const onBoard = useCallback(
    (expiryDate: string, board: TraderBoard) =>
      setBoards((known) => (known[expiryDate] === board ? known : { ...known, [expiryDate]: board })),
    [],
  );
  const chains = groupedByChain(
    positions.filter(
      (position) =>
        position.underlyingSymbol === underlyingSymbol &&
        position.netQuantity !== 0 &&
        !isExpiredPosition(position, now),
    ),
  );
  const ladder = bookLadderOf(
    chains.flatMap((group) => {
      const board = boards[group.expiryDate];
      return board
        ? [{ expiryDate: group.expiryDate, spot: board.SpotPrice, greeks: deskGreeksOf(group.positions, board) }]
        : [];
    }),
    volatilityMove,
  );
  const amount = (value: number) => (Number.isFinite(value) ? formatters.amount.format(Math.round(value)) : "—");
  const signOf = (value: number) => (value > 0 ? "positive" : value < 0 ? "negative" : "flat");
  const percent = new Intl.NumberFormat(formatters.amount.resolvedOptions().locale, {
    style: "percent",
    signDisplay: "exceptZero",
  });
  return (
    <section className="book-ladder" aria-label={t("positions.ladder.title", { underlying: underlyingSymbol })}>
      {chains.map((group) => (
        <ChainFeed
          key={group.expiryDate}
          underlyingSymbol={underlyingSymbol}
          expiryDate={group.expiryDate}
          onBoard={onBoard}
        />
      ))}
      <header className="book-ladder-header">
        <h3 className="panel-title">{t("positions.ladder.title", { underlying: underlyingSymbol })}</h3>
        <fieldset className="book-ladder-volatility" aria-label={t("positions.ladder.volatilityMove")}>
          {gridVolatilityMovesInPoints.map((points) => (
            <Button
              key={points}
              type="button"
              size="sm"
              variant={volatilityMove === points ? "secondary" : "outline"}
              aria-pressed={volatilityMove === points}
              onClick={() => setVolatilityMove(points)}
            >
              {t("positions.ladder.volatilityPoints", { points: points > 0 ? `+${points}` : String(points) })}
            </Button>
          ))}
        </fieldset>
      </header>
      {ladder.expiries.length === 0 ? (
        <p className="panel-hint">{t("positions.ladder.waiting")}</p>
      ) : (
        <table className="book-ladder-table">
          <thead>
            <tr>
              <th scope="col">{t("positions.ladder.spotMove")}</th>
              {ladder.expiries.map((expiry) => (
                <th key={expiry} scope="col">
                  {describeExpiry(expiry, formatters.expiry)}
                </th>
              ))}
              <th scope="col">{t("positions.ladder.book")}</th>
            </tr>
          </thead>
          <tbody>
            {ladder.rows.map((row) => (
              <tr key={row.spotMovePercent} data-spot-move={row.spotMovePercent}>
                <th scope="row">{percent.format(row.spotMovePercent / 100)}</th>
                {row.byExpiry.map((value, index) => (
                  <td key={ladder.expiries[index]} data-sign={signOf(value)}>
                    {amount(value)}
                  </td>
                ))}
                <td className="book-ladder-total" data-sign={signOf(row.total)}>
                  {amount(row.total)}
                </td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            {(
              [
                ["delta", ladder.delta, ladder.totalDelta, (value: number) => formatters.greek.format(value)],
                ["vegaPerPoint", ladder.vegaPerPoint, ladder.totalVegaPerPoint, amount],
                ["thetaPerDay", ladder.thetaPerDay, ladder.totalThetaPerDay, amount],
              ] as const
            ).map(([greek, byExpiry, total, format]) => (
              <tr key={greek}>
                <th scope="row">{t(`positions.${greek}`)}</th>
                {byExpiry.map((value, index) => (
                  <td key={ladder.expiries[index]}>{format(value)}</td>
                ))}
                <td className="book-ladder-total">{format(total)}</td>
              </tr>
            ))}
          </tfoot>
        </table>
      )}
    </section>
  );
}
