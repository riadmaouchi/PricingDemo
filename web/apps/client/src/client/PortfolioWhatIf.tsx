import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Input } from "@/components/ui/input";
import { addPortfolioMessages } from "../i18n/portfolioMessages";
import { type PortfolioMove, type PortfolioValuation, portfolioMoveOf } from "./portfolioMarks";
import "./PortfolioWhatIf.css";

addPortfolioMessages();

const moveBounds: Record<keyof PortfolioMove, readonly [number, number]> = {
  spotMovePercent: [-50, 50],
  volatilityMovePoints: [-30, 30],
  daysAhead: [0, 365],
};
const moveFields = ["spotMovePercent", "volatilityMovePoints", "daysAhead"] as const;

const isWithinBounds = (field: keyof PortfolioMove, text: string) => {
  const value = Number(text);
  const [lowest, highest] = moveBounds[field];
  return text.trim() !== "" && Number.isFinite(value) && value >= lowest && value <= highest;
};

export function PortfolioWhatIf({ valuation }: Readonly<{ valuation: PortfolioValuation }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const inputId = useId();
  const [draft, setDraft] = useState<Record<keyof PortfolioMove, string>>({
    spotMovePercent: "-10",
    volatilityMovePoints: "0",
    daysAhead: "0",
  });
  const isValid = moveFields.every((field) => isWithinBounds(field, draft[field]));
  const outcome = isValid
    ? portfolioMoveOf(valuation, {
        spotMovePercent: Number(draft.spotMovePercent),
        volatilityMovePoints: Number(draft.volatilityMovePoints),
        daysAhead: Number(draft.daysAhead),
      })
    : null;
  return (
    <section className="portfolio-what-if" aria-label={t("client.portfolio.whatIf.title")}>
      <h3 className="panel-title">{t("client.portfolio.whatIf.title")}</h3>
      <div className="portfolio-what-if-inputs">
        {moveFields.map((field) => (
          <div key={field} className="portfolio-what-if-input">
            <label htmlFor={`${inputId}-${field}`}>{t(`client.portfolio.whatIf.${field}`)}</label>
            <Input
              id={`${inputId}-${field}`}
              type="number"
              inputMode="decimal"
              step={field === "volatilityMovePoints" ? 0.5 : 1}
              value={draft[field]}
              aria-invalid={!isWithinBounds(field, draft[field])}
              onChange={(event) => setDraft((current) => ({ ...current, [field]: event.target.value }))}
            />
          </div>
        ))}
      </div>
      <output className="portfolio-what-if-outcome" data-sign={outcome === null ? undefined : Math.sign(outcome)}>
        {outcome === null
          ? t(isValid ? "client.portfolio.whatIf.waiting" : "client.portfolio.whatIf.outOfBounds")
          : t("client.portfolio.whatIf.outcome", {
              amount: `${outcome > 0 ? "+" : ""}${formatters.price.format(outcome)}`,
            })}
      </output>
      <p className="panel-hint">{t("client.portfolio.whatIf.hint")}</p>
    </section>
  );
}
