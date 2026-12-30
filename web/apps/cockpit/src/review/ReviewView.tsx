import { type ComponentType, lazy, Suspense, useState } from "react";
import { useTranslation } from "react-i18next";
import { LoadingState } from "@/components/kit/LoadingState";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { HandoverPage } from "./HandoverPage";
import { TakingOverPage } from "./TakingOverPage";
import "./ReviewView.css";

addCockpitViewMessages();

const pageNames = ["takingOver", "dayReport", "clientProfits", "requestAnalysis", "rulesReview", "handover"] as const;
type ReviewPage = (typeof pageNames)[number];

const reviewPages: Record<ReviewPage, ComponentType> = {
  takingOver: TakingOverPage,
  dayReport: lazy(() => import("../analysis/DayReport").then((module) => ({ default: module.DayReport }))),
  clientProfits: lazy(() =>
    import("../analysis/ClientProfitability").then((module) => ({ default: module.ClientProfitability })),
  ),
  requestAnalysis: lazy(() => import("../analysis/RequestPivot").then((module) => ({ default: module.RequestPivot }))),
  rulesReview: lazy(() => import("./RulesReview").then((module) => ({ default: module.RulesReview }))),
  handover: HandoverPage,
};

export function ReviewView() {
  const { t } = useTranslation();
  const [page, setPage] = useState<ReviewPage>("takingOver");
  const Page = reviewPages[page];
  return (
    <div className="review">
      <ToggleGroup
        type="single"
        value={page}
        onValueChange={(chosen) => setPage(pageNames.find((name) => name === chosen) ?? page)}
        aria-label={t("review.pages")}
        className="review-pages"
      >
        {pageNames.map((name) => (
          <ToggleGroupItem key={name} value={name}>
            {t(`${name}.title`)}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
      <div className="review-page">
        <Suspense fallback={<LoadingState label={t("review.loading")} />}>
          <Page />
        </Suspense>
      </div>
    </div>
  );
}
