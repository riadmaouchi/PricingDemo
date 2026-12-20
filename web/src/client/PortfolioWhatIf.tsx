import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Input } from "@/components/ui/input";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { type PortfolioMove, type PortfolioValuation, portfolioMoveOf } from "./portfolioMarks";
import "./PortfolioWhatIf.css";

const moveBounds: Record<keyof PortfolioMove, number> = { spotMovePercent: 50, volatilityMovePoints: 30 };
const moveFields = ["spotMovePercent", "volatilityMovePoints"] as const;

const isWithinBounds = (field: keyof PortfolioMove, text: string) => {
  const value = Number(text);
  return text.trim() !== "" && Number.isFinite(value) && Math.abs(value) <= moveBounds[field];
};

export function PortfolioWhatIf({ valuation }: Readonly<{ valuation: PortfolioValuation }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const inputId = useId();
  const [draft, setDraft] = useState<Record<keyof PortfolioMove, string>>({
    spotMovePercent: "-10",
    volatilityMovePoints: "0",
  });
  const isValid = moveFields.every((field) => isWithinBounds(field, draft[field]));
  const outcome = isValid
    ? portfolioMoveOf(valuation, {
        spotMovePercent: Number(draft.spotMovePercent),
        volatilityMovePoints: Number(draft.volatilityMovePoints),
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
              step={field === "spotMovePercent" ? 1 : 0.5}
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
