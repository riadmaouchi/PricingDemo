import { lazy, Suspense, useState } from "react";
import { useTranslation } from "react-i18next";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import "./RequestAnalysis.css";

addCockpitViewMessages();

const RequestPivot = lazy(() => import("./RequestPivot").then((module) => ({ default: module.RequestPivot })));

export function RequestAnalysis() {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  return (
    <section className="request-analysis" aria-label={t("requestAnalysis.title")}>
      <button
        type="button"
        className="request-analysis-toggle"
        aria-expanded={isOpen}
        onClick={() => setIsOpen((shown) => !shown)}
      >
        {t("requestAnalysis.title")}
      </button>
      {isOpen && (
        <Suspense fallback={<LoadingState label={t("requestAnalysis.loading")} />}>
          <RequestPivot />
        </Suspense>
      )}
    </section>
  );
}
