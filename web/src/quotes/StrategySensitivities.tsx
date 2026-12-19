import "./StrategySensitivities.css";
import { useTranslation } from "react-i18next";
import type { TraderBoard } from "../chains/traderBoard";
import { useDeskFormatters } from "../i18n/deskLanguage";
import type { PayoffLeg } from "./payoff";
import { strategyGreeksOf, strategyMovesOf } from "./strategyGreeks";

type StrategySensitivitiesProps = { legs: readonly PayoffLeg[]; board: TraderBoard; quantity: number };

export function StrategySensitivities({ legs, board, quantity }: Readonly<StrategySensitivitiesProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const greeks = strategyGreeksOf(legs, board, quantity);
  const spot = Number.isFinite(board.Forward) ? board.Forward : board.SpotPrice;
  if (greeks === null || !Number.isFinite(spot) || spot <= 0) {
    return null;
  }
  const moves = strategyMovesOf(greeks, spot);
  const move = formatters.price.format(moves.spotMove);
  const outcomes = [
    { condition: t("quotes.payoff.sensitivities.spotRises", { move }), value: moves.ifSpotRises },
    { condition: t("quotes.payoff.sensitivities.spotFalls", { move }), value: moves.ifSpotFalls },
    { condition: t("quotes.payoff.sensitivities.volatilityRises"), value: moves.perVolatilityPoint },
    { condition: t("quotes.payoff.sensitivities.dayPasses"), value: moves.perDay },
  ];
  return (
    <section className="strategy-sensitivities" aria-label={t("quotes.payoff.sensitivities.title")}>
      <h3>{t("quotes.payoff.sensitivities.title")}</h3>
      <dl>
        {outcomes.map(({ condition, value }) => (
          <div key={condition}>
            <dt>{condition}</dt>
            <dd className={value < 0 ? "payoff-summary-loss" : "payoff-summary-gain"}>
              {t(value < 0 ? "quotes.payoff.sensitivities.loses" : "quotes.payoff.sensitivities.gains", {
                amount: formatters.price.format(Math.abs(value)),
              })}
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}
