import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { rejectionReasonShown } from "@pricing/desk-kit/quotes/quoteStreams";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useQuery } from "@tanstack/react-query";
import { HistoryIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { addPortfolioMessages } from "../i18n/portfolioMessages";
import { csvOf, exportFileNameOf, filteredBy, type OutcomeFilter, outcomeFilters } from "./activityExport";
import { download } from "./download";
import { ExecutionQuality } from "./ExecutionQuality";
import { executionQualityOf } from "./executionReport";
import { LivePortfolio } from "./LivePortfolio";
import { MarginFigure } from "./MarginFigure";
import { OwnTokenAccount } from "./OwnTokenAccount";
import { portfolioOf } from "./portfolio";
import { RequestLine } from "./RequestLine";
import "./OwnTrades.css";

addPortfolioMessages();

export type OwnRequestLeg = {
  optionId: string;
  underlyingSymbol: string;
  expiryDate: string;
  strike: number;
  right: string;
  ratio: number;
  direction: string;
};

export type OwnRequest = {
  requestId: string;
  strategyName: string;
  underlyingSymbol: string;
  legs: OwnRequestLeg[];
  quantity: number;
  requestedAt: string;
  settledAt: string;
  outcome: string;
  tradeId: string | null;
  tradeSide: string | null;
  tradePrice: number | null;
  rejectionReason: string | null;
  screenMidAtTrade?: number | null | undefined;
  tradedAt?: string | null | undefined;
};

export const ownRequestsPath = "/api/request-history/mine";

type ChainNavigation = {
  onTrade?: (() => void) | undefined;
  onShowChain?: ((chain: ChainSelection) => void) | undefined;
};

export function useOwnRequests() {
  return useQuery({
    queryKey: ["own-requests"],
    queryFn: () => readFromGateway<OwnRequest[]>(ownRequestsPath),
    refetchInterval: 10_000,
  });
}

export function OwnPortfolioPage({ onTrade, onShowChain }: Readonly<ChainNavigation>) {
  const { t } = useTranslation();
  const requests = useOwnRequests();
  return (
    <section className="own-trades" aria-label={t("client.sections.portfolio")}>
      {requests.isError && (
        <EmptyState
          tone="error"
          icon={<HistoryIcon size={18} />}
          title={t("trades.unavailable")}
          hint={t("client.portfolio.unavailableHint")}
        />
      )}
      {!requests.isError && requests.isLoading && <LoadingState label={t("trades.loading")} />}
      {requests.isSuccess && <OwnPortfolio requests={requests.data} onTrade={onTrade} onShowChain={onShowChain} />}
      <OwnTokenAccount />
    </section>
  );
}

function OwnPortfolio({
  requests,
  onTrade,
  onShowChain,
}: Readonly<{ requests: readonly OwnRequest[] } & ChainNavigation>) {
  const today = new Date(useDeskClock().now()).toISOString().slice(0, 10);
  return (
    <LivePortfolio
      portfolio={portfolioOf(requests, today)}
      margin={<MarginFigure />}
      onTrade={onTrade}
      onShowChain={onShowChain}
    />
  );
}

export function OwnTrades({
  onTrade,
  onShowChain,
  withPortfolio = true,
}: Readonly<ChainNavigation & { withPortfolio?: boolean }> = {}) {
  const { t } = useTranslation();
  const requests = useOwnRequests();
  const [filter, setFilter] = useState<OutcomeFilter>("all");
  const shown = filteredBy(requests.data ?? [], filter);
  const now = useNow(10_000);
  const today = new Date(now).toISOString().slice(0, 10);
  const exportCsv = (exported: readonly OwnRequest[]) => {
    download(
      csvOf(exported, (reason) => rejectionReasonShown(reason, t)),
      "text/csv",
      exportFileNameOf(today),
    );
  };
  return (
    <section className="own-trades" aria-label={t("trades.title")}>
      {withPortfolio && (requests.data ?? []).length > 0 && (
        <OwnPortfolio requests={requests.data ?? []} onTrade={onTrade} onShowChain={onShowChain} />
      )}
      <ExecutionQuality windows={executionQualityOf(requests.data ?? [], now)} />
      <h2 className="panel-title">{t("trades.title")}</h2>
      {(requests.data ?? []).length > 0 && (
        <div className="own-trades-tools">
          <fieldset className="own-trades-filter" aria-label={t("trades.filter")}>
            {outcomeFilters.map((candidate) => (
              <Button
                key={candidate}
                type="button"
                size="sm"
                variant={filter === candidate ? "secondary" : "ghost"}
                aria-pressed={filter === candidate}
                onClick={() => setFilter(candidate)}
              >
                {t(`trades.filters.${candidate}`)}
              </Button>
            ))}
          </fieldset>
          <Button type="button" size="sm" variant="outline" onClick={() => exportCsv(shown)}>
            {t("trades.exportCsv")}
          </Button>
        </div>
      )}
      {requests.isError && (
        <p className="quote-notice" role="alert">
          {t("trades.unavailable")}
        </p>
      )}
      {!requests.isError &&
        (requests.data ?? []).length === 0 &&
        (requests.isLoading ? (
          <div className="grid-skeleton" role="status" aria-label={t("trades.loading")} />
        ) : (
          <EmptyState
            icon={<HistoryIcon size={18} />}
            title={t("trades.empty")}
            hint={t("client.activity.tradesHint")}
          />
        ))}
      {(requests.data ?? []).length > 0 && (
        <ol className="activity-timeline" aria-label={t("client.activity.timeline")}>
          {shown.map((request) => (
            <RequestLine key={request.requestId} request={request} now={now} onShowChain={onShowChain} />
          ))}
        </ol>
      )}
    </section>
  );
}
