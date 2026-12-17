import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { readFromGateway } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";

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

const knownOutcomes = ["Accepted", "Rejected", "Cancelled", "Expired"] as const;

function outcomeOf(outcome: string): (typeof knownOutcomes)[number] | "other" {
  return knownOutcomes.find((known) => known === outcome) ?? "other";
}

export function OwnTrades() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const requests = useQuery({
    queryKey: ["own-requests"],
    queryFn: () => readFromGateway<OwnRequest[]>(ownRequestsPath),
    refetchInterval: 10_000,
  });
  const legsOf = (request: OwnRequest) =>
    request.legs
      .map(
        (leg) =>
          `${leg.direction === "Sell" ? "−" : "+"}${leg.ratio} ${leg.underlyingSymbol} ${formatters.expiry.format(new Date(`${leg.expiryDate}T00:00:00Z`))} ${formatters.strike.format(leg.strike)} ${t(`trades.rights.${leg.right === "Put" ? "Put" : "Call"}`)}`,
      )
      .join(" · ");
  return (
    <section className="own-trades" aria-label={t("trades.title")}>
      <h2 className="panel-title">{t("trades.title")}</h2>
      {requests.isError && (
        <p className="quote-notice" role="alert">
          {t("trades.unavailable")}
        </p>
      )}
      {!requests.isError && (requests.data ?? []).length === 0 && (
        <p className="panel-hint">{requests.isLoading ? t("trades.loading") : t("trades.empty")}</p>
      )}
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
            {(requests.data ?? []).map((request) => (
              <tr
                key={request.requestId}
                className={`own-trade own-trade--${outcomeOf(request.outcome).toLowerCase()}`}
              >
                <td>{formatters.time.format(new Date(request.settledAt))}</td>
                <td>
                  <span className="own-trade-strategy">{request.strategyName}</span> {legsOf(request)}
                </td>
                <td>{formatters.amount.format(request.quantity)}</td>
                <td title={request.rejectionReason ?? undefined}>
                  {t(`trades.outcomes.${outcomeOf(request.outcome)}`)}
                </td>
                <td>{request.tradeSide ? t(`trades.sides.${request.tradeSide === "Sell" ? "Sell" : "Buy"}`) : "—"}</td>
                <td>{request.tradePrice === null ? "—" : formatters.price.format(request.tradePrice)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
