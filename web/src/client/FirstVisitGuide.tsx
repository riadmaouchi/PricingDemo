import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import {
  type FirstVisitStep,
  firstVisitSteps,
  nextStepOf,
  type SeenGuidesGateway,
  seenGuidesOnTheGateway,
  useFirstVisitGuide,
} from "./firstVisit";
import "./FirstVisitGuide.css";

export function FirstVisitGuide({ gateway = seenGuidesOnTheGateway }: Readonly<{ gateway?: SeenGuidesGateway }>) {
  const { t } = useTranslation();
  const { isShown, dismiss } = useFirstVisitGuide(gateway);
  const [step, setStep] = useState<FirstVisitStep>("expiry");
  if (!isShown) {
    return null;
  }
  const next = nextStepOf(step);
  return (
    <section className="first-visit" aria-label={t("client.guide.title")}>
      <p className="first-visit-progress">
        {t("client.guide.progress", { step: firstVisitSteps.indexOf(step) + 1, steps: firstVisitSteps.length })}
      </p>
      <h2 className="first-visit-title">{t(`client.guide.steps.${step}.title`)}</h2>
      <p className="first-visit-text">{t(`client.guide.steps.${step}.text`)}</p>
      <div className="first-visit-actions">
        <Button type="button" size="sm" onClick={() => (next ? setStep(next) : dismiss())}>
          {t(next ? "client.guide.next" : "client.guide.done")}
        </Button>
        {next && (
          <Button type="button" size="sm" variant="ghost" onClick={dismiss}>
            {t("client.guide.skip")}
          </Button>
        )}
      </div>
    </section>
  );
}
