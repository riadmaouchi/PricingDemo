import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import type { ExplainedPart, WaterfallStep } from "./bookRisk";
import "./ProfitAndLossParts.css";

addCockpitViewMessages();

export type ResultPart = ExplainedPart | "trades" | "hedges";

export function ExplainedResult<Part extends ResultPart>({
  steps,
  amounts,
  since,
  onNewReference,
  children,
}: Readonly<{
  steps: readonly WaterfallStep<Part>[];
  amounts: Readonly<Record<Part, number>>;
  since: number;
  onNewReference: () => void;
  children?: ReactNode;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <section className="desk-explain" aria-label={t("positions.explain.title")}>
      <header className="desk-explain-header">
        <h3 className="provider-section-title">
          {t("positions.explain.title")} · {t("positions.explain.since", { time: formatters.time.format(since) })}
        </h3>
        <button type="button" className="desk-explain-reset" onClick={onNewReference}>
          {t("positions.explain.newReference")}
        </button>
      </header>
      <dl className="desk-explain-parts">
        {steps.map((step) => (
          <div
            key={step.part}
            className={`desk-explain-part desk-explain-part--${step.part} desk-explain-part--${
              step.to >= step.from ? "gain" : "loss"
            }`}
          >
            <dt>{t(`positions.explain.${step.part as ResultPart}`)}</dt>
            <span className="desk-explain-track" aria-hidden="true">
              <span
                className="desk-explain-bar"
                style={{ left: `${step.leftPercent}%`, width: `${step.widthPercent}%` }}
              />
            </span>
            <dd>{formatters.price.format(amounts[step.part])}</dd>
          </div>
        ))}
      </dl>
      {children}
    </section>
  );
}
