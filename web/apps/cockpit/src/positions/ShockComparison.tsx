import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { Trash2Icon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  longestShockName,
  mostSavedShocks,
  type NamedShock,
  namedShocksOf,
  readSavedShocks,
  type SavedShock,
  savedShocksKey,
  shockHedgeOf,
  shockOutcomesOf,
  withoutShock,
  withShock,
  worstOutcomeOf,
} from "./namedShocks";
import type { DeskGreeks } from "./positionMarks";
import type { WhatIfScenario } from "./whatIfScenario";
import "./ShockComparison.css";

function shocksOfThisBrowser(): SavedShock[] {
  try {
    return readSavedShocks(window.localStorage.getItem(savedShocksKey));
  } catch {
    return [];
  }
}

function keepShocks(shocks: readonly SavedShock[]) {
  try {
    window.localStorage.setItem(savedShocksKey, JSON.stringify(shocks));
  } catch {
    return;
  }
}

export function ShockComparison({
  greeks,
  spot,
  scenario,
  onChoose,
}: Readonly<{
  greeks: DeskGreeks;
  spot: number;
  scenario: WhatIfScenario;
  onChoose: (scenario: WhatIfScenario) => void;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [saved, setSaved] = useState(shocksOfThisBrowser);
  const [name, setName] = useState("");
  const outcomes = shockOutcomesOf(greeks, spot, namedShocksOf(saved));
  const worst = worstOutcomeOf(outcomes);
  const hedge = shockHedgeOf(outcomes, spot);
  const keep = (next: SavedShock[]) => {
    setSaved(next);
    keepShocks(next);
  };
  const nameOf = (shock: NamedShock) => shock.saved ?? t(`positions.shocks.usual.${shock.usual}`);
  const movesOf = ({ spotMovePercent, volatilityMovePoints, daysAhead }: WhatIfScenario) =>
    [
      t("positions.whatIf.spotMove", { move: `${formatters.volatilityPoints.format(spotMovePercent)} %` }),
      t("positions.whatIf.volatilityMove", { move: formatters.volatilityPoints.format(volatilityMovePoints) }),
      ...(daysAhead > 0 ? [t("positions.shocks.days", { count: daysAhead })] : []),
    ].join(" · ");
  const isFull = saved.length >= mostSavedShocks && !saved.some((shock) => shock.name === name.trim());
  return (
    <section className="named-shocks" aria-label={t("positions.shocks.title")}>
      <h4 className="panel-title">{t("positions.shocks.title")}</h4>
      <ul className="named-shocks-list">
        {outcomes.map(({ shock, profitAndLoss }) => (
          <li key={shock.key} className="named-shock">
            <button type="button" className="named-shock-choice" onClick={() => onChoose(shock.scenario)}>
              <span className="named-shock-name">{nameOf(shock)}</span>{" "}
              {worst?.shock.key === shock.key && profitAndLoss.total < 0 && (
                <span className="named-shock-worst">{t("positions.shocks.worst")}</span>
              )}{" "}
              <span className="named-shock-moves">{movesOf(shock.scenario)}</span>{" "}
              <span className={profitAndLoss.total < 0 ? "named-shock-loss" : "named-shock-gain"}>
                {formatters.price.format(profitAndLoss.total)}
              </span>
            </button>
            {shock.saved !== undefined && (
              <Button
                type="button"
                size="icon-xs"
                variant="ghost"
                aria-label={t("positions.shocks.forget", { name: shock.saved })}
                onClick={() => keep(withoutShock(saved, shock.saved))}
              >
                <Trash2Icon />
              </Button>
            )}
          </li>
        ))}
      </ul>
      <p className="named-shocks-hedge">
        {hedge === null
          ? t("positions.shocks.noHedge")
          : t(hedge.underlyingUnits > 0 ? "positions.shocks.buyHedge" : "positions.shocks.sellHedge", {
              units: formatters.amount.format(Math.abs(hedge.underlyingUnits)),
              worst: formatters.price.format(worst?.profitAndLoss.total ?? 0),
              hedged: formatters.price.format(hedge.worstTotal),
            })}
      </p>
      <form
        className="named-shocks-save"
        onSubmit={(event) => {
          event.preventDefault();
          keep(withShock(saved, name, scenario));
          setName("");
        }}
      >
        <Input
          aria-label={t("positions.shocks.name")}
          placeholder={t("positions.shocks.name")}
          value={name}
          maxLength={longestShockName}
          onChange={(event) => setName(event.target.value)}
        />
        <Button type="submit" size="sm" variant="outline" disabled={name.trim() === "" || isFull}>
          {t("positions.shocks.save")}
        </Button>
      </form>
      {isFull && <p className="panel-hint">{t("positions.shocks.full", { count: mostSavedShocks })}</p>}
    </section>
  );
}
