import { useQuery } from "@tanstack/react-query";
import { HistoryIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { Button } from "@/components/ui/button";
import type { ChainSelection } from "../chains/useOptionChainStream";
import { readFromGateway } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { relativeTimeOf } from "../i18n/relativeTime";
import { rejectionReasonShown } from "../quotes/quoteStreams";
import { useDeskClock } from "../shell/deskClock";
import { useNow } from "../shell/useNow";
import { csvOf, exportFileNameOf, filteredBy, type OutcomeFilter, outcomeFilters } from "./activityExport";
import { LivePortfolio } from "./LivePortfolio";
import { portfolioOf } from "./portfolio";
import "./OwnTrades.css";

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
};

export const ownRequestsPath = "/api/request-history/mine";

const knownOutcomes = ["Traded", "Rejected", "Cancelled", "Expired"] as const;

function outcomeOf(outcome: string): (typeof knownOutcomes)[number] | "other" {
  return knownOutcomes.find((known) => known === outcome) ?? "other";
}

type ChainNavigation = {
  onTrade?: (() => void) | undefined;
  onShowChain?: ((chain: ChainSelection) => void) | undefined;
};

function OwnPortfolio({
  requests,
  onTrade,
  onShowChain,
}: Readonly<{ requests: readonly OwnRequest[] } & ChainNavigation>) {
  const today = new Date(useDeskClock().now()).toISOString().slice(0, 10);
  return <LivePortfolio portfolio={portfolioOf(requests, today)} onTrade={onTrade} onShowChain={onShowChain} />;
}

export function OwnTrades({ onTrade, onShowChain }: Readonly<ChainNavigation> = {}) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const requests = useQuery({
    queryKey: ["own-requests"],
    queryFn: () => readFromGateway<OwnRequest[]>(ownRequestsPath),
    refetchInterval: 10_000,
  });
  const [filter, setFilter] = useState<OutcomeFilter>("all");
  const shown = filteredBy(requests.data ?? [], filter);
  const now = useNow(10_000);
  const today = new Date(now).toISOString().slice(0, 10);
  const exportCsv = (exported: readonly OwnRequest[]) => {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob([csvOf(exported)], { type: "text/csv;charset=utf-8" }));
    link.download = exportFileNameOf(today);
    link.click();
    URL.revokeObjectURL(link.href);
  };
  const legOf = (leg: OwnRequest["legs"][number]) => {
    const direction = leg.direction === "Sell" ? "−" : "+";
    const expiry = formatters.expiry.format(new Date(`${leg.expiryDate}T00:00:00Z`));
    const right = t(leg.right === "Put" ? "trades.rights.Put" : "trades.rights.Call");
    return [`${direction}${leg.ratio}`, leg.underlyingSymbol, expiry, formatters.strike.format(leg.strike), right].join(
      " ",
    );
  };
  const legsOf = (request: OwnRequest) => request.legs.map(legOf).join(" · ");
  const sideOf = (request: OwnRequest) => {
    if (!request.tradeSide) {
      return "—";
    }
    return t(request.tradeSide === "Sell" ? "trades.sides.Sell" : "trades.sides.Buy");
  };
  return (
    <section className="own-trades" aria-label={t("trades.title")}>
      {(requests.data ?? []).length > 0 && (
        <OwnPortfolio requests={requests.data ?? []} onTrade={onTrade} onShowChain={onShowChain} />
      )}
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
        <table className="own-trades-table">
          <caption className="sr-only">{t("trades.title")}</caption>
          <thead>
            <tr>
              {(["settledAt", "instrument", "quantity", "outcome", "side", "price"] as const).map((column) => (
                <th key={column} scope="col">
                  {t(`trades.columns.${column}`)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {shown.map((request) => (
              <tr
                key={request.requestId}
                className={`own-trade own-trade--${outcomeOf(request.outcome).toLowerCase()}`}
              >
                <td
                  title={`${formatters.expiry.format(new Date(request.settledAt))} ${formatters.time.format(new Date(request.settledAt))}`}
                >
                  {relativeTimeOf(Date.parse(request.settledAt), now, formatters.relativeTime)}
                </td>
                <td>
                  <span className="own-trade-strategy">{request.strategyName}</span> {legsOf(request)}
                </td>
                <td>{formatters.amount.format(request.quantity)}</td>
                <td
                  title={
                    request.rejectionReason === null ? undefined : rejectionReasonShown(request.rejectionReason, t)
                  }
                >
                  {t(`trades.outcomes.${outcomeOf(request.outcome)}`)}
                </td>
                <td>{sideOf(request)}</td>
                <td>{request.tradePrice === null ? "—" : formatters.price.format(request.tradePrice)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
