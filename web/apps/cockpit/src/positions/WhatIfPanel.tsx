import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { DeskGreeks } from "./positionMarks";
import { ShockComparison } from "./ShockComparison";
import {
  gridSpotMovesInPercent,
  gridVolatilityMovesInPoints,
  isWithinBounds,
  neutralScenario,
  readWhatIfScenario,
  scenarioGridOf,
  scenarioProfitAndLossOf,
  type WhatIfScenario,
  whatIfScenarioStorageKey,
} from "./whatIfScenario";
import "./ProfitAndLossParts.css";
import "./WhatIfPanel.css";

const scenarioFields = ["spotMovePercent", "volatilityMovePoints", "daysAhead"] as const;

const fieldSteps: Record<keyof WhatIfScenario, number> = {
  spotMovePercent: 0.5,
  volatilityMovePoints: 0.5,
  daysAhead: 1,
};

function savedScenario(): WhatIfScenario {
  try {
    return readWhatIfScenario(window.localStorage.getItem(whatIfScenarioStorageKey));
  } catch {
    return neutralScenario;
  }
}

function saveScenario(scenario: WhatIfScenario) {
  try {
    window.localStorage.setItem(whatIfScenarioStorageKey, JSON.stringify(scenario));
  } catch {
    return;
  }
}

function draftOf(scenario: WhatIfScenario): Record<keyof WhatIfScenario, string> {
  return {
    spotMovePercent: String(scenario.spotMovePercent),
    volatilityMovePoints: String(scenario.volatilityMovePoints),
    daysAhead: String(scenario.daysAhead),
  };
}

export function WhatIfPanel({ greeks, spot }: Readonly<{ greeks: DeskGreeks; spot: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [scenario, setScenario] = useState(savedScenario);
  const [draft, setDraft] = useState(() => draftOf(scenario));
  const outcome = scenarioProfitAndLossOf(greeks, spot, scenario);
  const grid = scenarioGridOf(greeks, spot, scenario.daysAhead);
  const choose = (next: WhatIfScenario) => {
    setScenario(next);
    setDraft(draftOf(next));
    saveScenario(next);
  };
  const type = (field: keyof WhatIfScenario, text: string) => {
    setDraft((held) => ({ ...held, [field]: text }));
    const value = Number(text);
    if (text.trim() !== "" && isWithinBounds(field, value)) {
      const next = { ...scenario, [field]: value };
      setScenario(next);
      saveScenario(next);
    }
  };
  const isDraftValid = (field: keyof WhatIfScenario) =>
    draft[field].trim() !== "" && isWithinBounds(field, Number(draft[field]));
  const parts = ["delta", "gamma", "vega", "theta", "total"] as const;
  return (
    <section className="desk-what-if" aria-label={t("positions.whatIf.title")}>
      <header className="desk-explain-header">
        <h3 className="provider-section-title">{t("positions.whatIf.title")}</h3>
        <button type="button" className="desk-explain-reset" onClick={() => choose(neutralScenario)}>
          {t("positions.whatIf.reset")}
        </button>
      </header>
      <p className="panel-hint">{t("positions.whatIf.personal")}</p>
      <div className="desk-what-if-inputs">
        {scenarioFields.map((field) => (
          <div key={field} className="desk-what-if-input">
            <label>
              {t(`positions.whatIf.${field}`)}
              <input
                type="number"
                step={fieldSteps[field]}
                value={draft[field]}
                aria-invalid={!isDraftValid(field)}
                onChange={(event) => type(field, event.target.value)}
              />
            </label>
            {!isDraftValid(field) && <span className="desk-what-if-problem">{t("positions.whatIf.outOfBounds")}</span>}
          </div>
        ))}
      </div>
      <dl className="desk-explain-parts">
        {parts.map((part) => (
          <div key={part} className={`desk-explain-part desk-explain-part--${part}`}>
            <dt>{t(`positions.explain.${part}`)}</dt>
            <dd>{formatters.price.format(outcome[part])}</dd>
          </div>
        ))}
      </dl>
      <ShockComparison greeks={greeks} spot={spot} scenario={scenario} onChoose={choose} />
      <table className="desk-what-if-grid">
        <caption>{t("positions.whatIf.grid")}</caption>
        <thead>
          <tr>
            <td />
            {gridSpotMovesInPercent.map((move) => (
              <th key={move} scope="col">
                {t("positions.whatIf.spotMove", { move: formatters.volatilityPoints.format(move) })}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {gridVolatilityMovesInPoints.map((volatilityMove, row) => (
            <tr key={volatilityMove}>
              <th scope="row">
                {t("positions.whatIf.volatilityMove", { move: formatters.volatilityPoints.format(volatilityMove) })}
              </th>
              {gridSpotMovesInPercent.map((spotMove, column) => {
                const value = grid[row]?.[column] ?? Number.NaN;
                return (
                  <td key={spotMove} className={value < 0 ? "desk-what-if-loss" : "desk-what-if-gain"}>
                    {formatters.price.format(value)}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}
