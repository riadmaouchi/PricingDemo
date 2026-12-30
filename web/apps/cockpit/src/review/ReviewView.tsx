import { type ComponentType, lazy } from "react";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { PagedView } from "../shell/PagedView";
import { HandoverPage } from "./HandoverPage";
import { TakingOverPage } from "./TakingOverPage";

addCockpitViewMessages();

const DayReport = lazy(() => import("../analysis/DayReport").then((module) => ({ default: module.DayReport })));
const ClientProfitability = lazy(() =>
  import("../analysis/ClientProfitability").then((module) => ({ default: module.ClientProfitability })),
);
const RequestPivot = lazy(() =>
  import("../analysis/RequestPivot").then((module) => ({ default: module.RequestPivot })),
);
const RulesReview = lazy(() => import("./RulesReview").then((module) => ({ default: module.RulesReview })));

export function ReviewView() {
  const { t } = useTranslation();
  const page = (name: string, title: string, Page: ComponentType) => ({
    name,
    title,
    content: () => <Page />,
  });
  return (
    <PagedView
      label={t("review.pages")}
      loadingLabel={t("review.loading")}
      pages={[
        page("takingOver", t("takingOver.title"), TakingOverPage),
        page("dayReport", t("dayReport.title"), DayReport),
        page("clientProfits", t("clientProfits.title"), ClientProfitability),
        page("requestAnalysis", t("requestAnalysis.title"), RequestPivot),
        page("rulesReview", t("rulesReview.title"), RulesReview),
        page("handover", t("handover.title"), HandoverPage),
      ]}
    />
  );
}
