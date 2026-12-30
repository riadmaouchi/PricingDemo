import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { LoadingState } from "@/components/kit/LoadingState";
import type { UnderlyingPricingParameters } from "../chains/pricingParameters";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { allPricingParametersPath, allPricingParametersQueryKey } from "../parameters/marketReturn";
import { QuotingRulesComparison } from "../parameters/QuotingRulesComparison";
import { QuotingRulesStudies } from "../parameters/QuotingRulesStudies";
import "./RulesReview.css";

addCockpitViewMessages();

export function RulesReview() {
  const { t } = useTranslation();
  const { data, isError } = useQuery({
    queryKey: allPricingParametersQueryKey,
    queryFn: () => readFromGateway<UnderlyingPricingParameters[]>(allPricingParametersPath),
  });
  if (isError) {
    return <p role="alert">{t("rulesReview.unavailable")}</p>;
  }
  if (!data) {
    return <LoadingState label={t("review.loading")} />;
  }
  if (data.length === 0) {
    return <p className="panel-hint">{t("rulesReview.noUnderlying")}</p>;
  }
  const underlyingSymbols = data.map((parameters) => parameters.underlyingSymbol);
  return (
    <div className="rules-review">
      <QuotingRulesComparison underlyingSymbols={underlyingSymbols} />
      <QuotingRulesStudies underlyingSymbols={underlyingSymbols} />
    </div>
  );
}
