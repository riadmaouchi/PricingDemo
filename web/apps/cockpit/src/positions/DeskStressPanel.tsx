import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { DeskStressMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { estimatedChainsOf, type StressMove, stressScopeOf } from "./deskStress";
import { StressHedgesPanel } from "./StressHedgesPanel";
import "./DeskStressPanel.css";

const stressRefreshInMilliseconds = 15_000;

function StressGrid({ stress }: Readonly<{ stress: DeskStressMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [chosen, setChosen] = useState<string | null>(null);
  const symbols = stress.Underlyings.map((underlying) => underlying.UnderlyingSymbol);
  const underlyingSymbol = chosen !== null && symbols.includes(chosen) ? chosen : null;
  const { rows, worst } = stressScopeOf(stress, underlyingSymbol);
  const estimated = estimatedChainsOf(stress, underlyingSymbol);
  const signed = (value: number) => `${value > 0 ? "+" : ""}${formatters.amount.format(value)}`;
  const amount = (value: number) => (Number.isFinite(value) ? formatters.amount.format(Math.round(value)) : "—");
  const spotMove = (percent: number) => `${percent > 0 ? "+" : ""}${formatters.percent.format(percent / 100)}`;
  const isWorst = (move: StressMove) =>
    move.spotMoveInPercent === worst?.spotMoveInPercent && move.volatilityMoveInPoints === worst.volatilityMoveInPoints;
  const signOf = (value: number) => (value > 0 ? "positive" : value < 0 ? "negative" : "flat");
  return (
    <>
      <fieldset className="desk-stress-scope" aria-label={t("positions.stress.scope")}>
        {[null, ...symbols].map((symbol) => (
          <Button
            key={symbol ?? "desk"}
            type="button"
            size="sm"
            variant={symbol === underlyingSymbol ? "secondary" : "outline"}
            aria-pressed={symbol === underlyingSymbol}
            onClick={() => setChosen(symbol)}
          >
            {symbol ?? t("positions.stress.desk")}
          </Button>
        ))}
      </fieldset>
      <output className="desk-stress-worst" data-losing={worst !== null}>
        {worst === null
          ? t("positions.stress.noLoss")
          : t("positions.stress.worst", {
              loss: amount(worst.profitAndLoss),
              spot: spotMove(worst.spotMoveInPercent),
              volatility: signed(worst.volatilityMoveInPoints),
            })}
      </output>
      <table className="desk-stress-table">
        <caption>{t("positions.stress.grid")}</caption>
        <thead>
          <tr>
            <td />
            {stress.SpotMovesInPercent.map((move) => (
              <th key={move} scope="col">
                {spotMove(move)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.volatilityMoveInPoints}>
              <th scope="row">{t("positions.stress.volatilityMove", { move: signed(row.volatilityMoveInPoints) })}</th>
              {row.moves.map((move) => (
                <td
                  key={move.spotMoveInPercent}
                  data-sign={signOf(move.profitAndLoss)}
                  data-worst={isWorst(move) || undefined}
                >
                  {amount(move.profitAndLoss)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
      {estimated.length > 0 && (
        <p className="panel-hint">
          {t("positions.stress.estimated", {
            chains: estimated
              .map((chain) =>
                chain.expiryDate === null
                  ? t("positions.stress.hedge", { underlying: chain.underlyingSymbol })
                  : `${chain.underlyingSymbol} ${describeExpiry(chain.expiryDate, formatters.expiry)}`,
              )
              .join(", "),
          })}
        </p>
      )}
      {underlyingSymbol !== null && worst !== null && (
        <StressHedgesPanel key={underlyingSymbol} underlyingSymbol={underlyingSymbol} />
      )}
    </>
  );
}

export function DeskStressPanel() {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const stress = useQuery({
    queryKey: ["desk-stress"],
    queryFn: () => client.describeDeskStress(),
    refetchInterval: stressRefreshInMilliseconds,
  });
  const waiting = stress.isError ? t("positions.stress.unavailable") : t("positions.stress.waiting");
  return (
    <section className="desk-stress" aria-label={t("positions.stress.title")}>
      <h3 className="panel-title">{t("positions.stress.title")}</h3>
      <p className="panel-hint">{t("positions.stress.hint")}</p>
      {stress.data === undefined && <p className="panel-hint">{waiting}</p>}
      {stress.data?.Underlyings.length === 0 && <p className="panel-hint">{t("positions.stress.nothingHeld")}</p>}
      {stress.data !== undefined && stress.data.Underlyings.length > 0 && <StressGrid stress={stress.data} />}
    </section>
  );
}
