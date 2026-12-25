import type { Exploration } from "@pricing/desk-kit/exploration/explorationFrame";
import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import type { AnalysedRequest } from "./settledRequests";

addCockpitViewMessages();

export function useRequestExploration(requests: readonly AnalysedRequest[]): Exploration {
  const { t } = useTranslation();
  return useMemo(() => {
    const client = t("requestAnalysis.dimensions.client");
    const underlying = t("requestAnalysis.dimensions.underlying");
    const expiry = t("requestAnalysis.dimensions.expiry");
    const strategy = t("requestAnalysis.dimensions.strategy");
    const outcome = t("requestAnalysis.dimensions.outcome");
    const settledAt = t("requestAnalysis.settledAt");
    const counted = t("requestAnalysis.measures.requests");
    const traded = t("requestAnalysis.measures.traded");
    const contracts = t("requestAnalysis.measures.contracts");
    const markOut = t("requestAnalysis.measures.markOut");
    return {
      columns: {
        [client]: "string",
        [underlying]: "string",
        [expiry]: "date",
        [strategy]: "string",
        [outcome]: "string",
        [settledAt]: "datetime",
        [counted]: "integer",
        [traded]: "integer",
        [contracts]: "float",
        [markOut]: "float",
      },
      rows: requests.map((request) => ({
        [client]: request.client.slice(0, 8),
        [underlying]: request.underlying,
        [expiry]: request.expiry || null,
        [strategy]: request.strategy,
        [outcome]: t(`requestAnalysis.outcomes.${request.outcome}`),
        [settledAt]: Date.parse(request.settledAt),
        [counted]: 1,
        [traded]: request.traded,
        [contracts]: request.contracts,
        [markOut]: request.markOut,
      })),
      groupedBy: [client, underlying],
      measures: [counted, traded, contracts, markOut],
    };
  }, [requests, t]);
}
