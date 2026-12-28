import { lazy, type ReactNode, Suspense, useState } from "react";
import { useTranslation } from "react-i18next";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import "./RequestAnalysis.css";

addCockpitViewMessages();

const RequestPivot = lazy(() => import("./RequestPivot").then((module) => ({ default: module.RequestPivot })));

const ClientProfitability = lazy(() =>
  import("./ClientProfitability").then((module) => ({ default: module.ClientProfitability })),
);

const DayReport = lazy(() => import("./DayReport").then((module) => ({ default: module.DayReport })));

type AnalysisSectionProps = { title: string; loading: string; children: ReactNode };

function AnalysisSection({ title, loading, children }: Readonly<AnalysisSectionProps>) {
  const [isOpen, setIsOpen] = useState(false);
  return (
    <section className="request-analysis" aria-label={title}>
      <button
        type="button"
        className="request-analysis-toggle"
        aria-expanded={isOpen}
        onClick={() => setIsOpen((shown) => !shown)}
      >
        {title}
      </button>
      {isOpen && <Suspense fallback={<LoadingState label={loading} />}>{children}</Suspense>}
    </section>
  );
}

export function RequestAnalysis() {
  const { t } = useTranslation();
  return (
    <>
      <AnalysisSection title={t("dayReport.title")} loading={t("dayReport.loading")}>
        <DayReport />
      </AnalysisSection>
      <AnalysisSection title={t("requestAnalysis.title")} loading={t("requestAnalysis.loading")}>
        <RequestPivot />
      </AnalysisSection>
      <AnalysisSection title={t("clientProfits.title")} loading={t("clientProfits.loading")}>
        <ClientProfitability />
      </AnalysisSection>
    </>
  );
}
