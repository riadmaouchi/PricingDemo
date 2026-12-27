import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { GatewayRequestError, readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CloudOffIcon, SlidersHorizontalIcon } from "lucide-react";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  changeDeskMarks,
  changePricingParameters,
  deskMarksQueryKey,
  deskMarksRejectionOf,
  parametersFailureOf,
  pricingParametersQueryKey,
  type UnderlyingPricingParameters,
  useDeskMarks,
} from "../chains/pricingParameters";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { AutoPricingRulesEditor } from "../quotes/AutoPricingRulesEditor";
import { ExpiryHolds } from "./ExpiryHolds";
import { HedgeComparison } from "./HedgeComparison";
import {
  allPricingParametersPath,
  allPricingParametersQueryKey,
  areMarksNeutral,
  backToTheMarketOf,
  bySymbol,
  isOnTheMarket,
} from "./marketReturn";
import { QuotingRulesComparison } from "./QuotingRulesComparison";
import { QuotingRulesStudies } from "./QuotingRulesStudies";
import { VolatilityTermStructure } from "./VolatilityTermStructure";

addCockpitViewMessages();

function marksRejectionMessageOf(rejection: string | null) {
  if (rejection === "VersionConflict") {
    return "parameters.conflict";
  }
  const known = deskMarksRejectionOf(rejection);
  return known ? (`parameters.marks.rejections.${known}` as const) : "parameters.failed";
}

function ColumnHeaders({ labels }: Readonly<{ labels: readonly string[] }>) {
  const { t } = useTranslation();
  return (
    <thead>
      <tr>
        {labels.map((label) => (
          <th key={label} scope="col">
            {label}
          </th>
        ))}
        <th scope="col">
          <span className="sr-only">{t("parametersView.actions")}</span>
        </th>
      </tr>
    </thead>
  );
}

function ExpiryMarksRow({
  underlyingSymbol,
  expiryDate,
  reason,
}: Readonly<{ underlyingSymbol: string; expiryDate: string; reason: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const queryClient = useQueryClient();
  const marks = useDeskMarks(underlyingSymbol, expiryDate, true);
  const release = useMutation({
    mutationFn: (version: number) =>
      changeDeskMarks(underlyingSymbol, expiryDate, 0, 0, version, reason.trim() === "" ? null : reason.trim()),
    onSuccess: (change) => {
      queryClient.setQueryData(deskMarksQueryKey(underlyingSymbol, expiryDate), change.Marks);
      if (change.IsAccepted) {
        toast.success(t("parameters.marks.changed", { expiry: expiryDate }));
        return;
      }
      toast.error(t(marksRejectionMessageOf(change.Rejection)));
    },
    onError: () => toast.error(t("parameters.failed")),
  });
  if (!marks.data) {
    return null;
  }
  const latest = marks.data.Revisions[0];
  const neutral = areMarksNeutral(marks.data);
  return (
    <tr className={neutral ? "parameters-row" : "parameters-row parameters-row--held"}>
      <th scope="row">{formatters.expiry.format(new Date(`${expiryDate}T00:00:00Z`))}</th>
      <td>{formatters.volatilityPoints.format(marks.data.AtTheMoneyShift)}</td>
      <td>{formatters.volatilityPoints.format(marks.data.SkewShift)}</td>
      <td>{latest ? latest.ChangedBy : "—"}</td>
      <td>{latest?.Reason ?? ""}</td>
      <td>
        {!neutral && (
          <Button
            variant="outline"
            size="sm"
            disabled={release.isPending}
            onClick={() => release.mutate(marks.data.Version)}
          >
            {t("parameters.marks.backToMarket")}
          </Button>
        )}
      </td>
    </tr>
  );
}

function UnderlyingMarks({ underlyingSymbol, reason }: Readonly<{ underlyingSymbol: string; reason: string }>) {
  const { t } = useTranslation();
  const expiries = useQuery({
    queryKey: ["expiries", underlyingSymbol],
    queryFn: () =>
      readFromGateway<string[]>(`/api/instruments/underlyings/${encodeURIComponent(underlyingSymbol)}/expiries`),
  });
  return (
    <table className="parameters-table parameters-table--marks">
      <caption>{t("parametersView.marksOf", { underlying: underlyingSymbol })}</caption>
      <ColumnHeaders
        labels={[
          t("parametersView.expiry"),
          t("parameters.marks.atTheMoneyShift"),
          t("parameters.marks.skewShift"),
          t("parametersView.changedBy"),
          t("parametersView.reason"),
        ]}
      />
      <tbody>
        {(expiries.data ?? []).map((expiryDate) => (
          <ExpiryMarksRow
            key={expiryDate}
            underlyingSymbol={underlyingSymbol}
            expiryDate={expiryDate}
            reason={reason}
          />
        ))}
      </tbody>
    </table>
  );
}

function UnderlyingParametersRow({
  parameters,
  reason,
  isExpanded,
  onToggle,
}: Readonly<{ parameters: UnderlyingPricingParameters; reason: string; isExpanded: boolean; onToggle: () => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const queryClient = useQueryClient();
  const release = useMutation({
    mutationFn: () => changePricingParameters(parameters.underlyingSymbol, backToTheMarketOf(parameters, reason)),
    onSuccess: () => toast.success(t("parameters.changed", { underlying: parameters.underlyingSymbol })),
    onError: (error) =>
      toast.error(t(error instanceof GatewayRequestError ? parametersFailureOf(error) : "parameters.failed")),
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: allPricingParametersQueryKey });
      void queryClient.invalidateQueries({ queryKey: pricingParametersQueryKey(parameters.underlyingSymbol) });
    },
  });
  const onTheMarket = isOnTheMarket(parameters);
  return (
    <tr className={onTheMarket ? "parameters-row" : "parameters-row parameters-row--held"}>
      <th scope="row">
        <button type="button" className="parameters-expand" aria-expanded={isExpanded} onClick={onToggle}>
          {parameters.underlyingSymbol}
        </button>
      </th>
      <td>{formatters.volatility.format(parameters.volatility)}</td>
      <td>{formatters.rate.format(parameters.riskFreeRate)}</td>
      <td>{formatters.rate.format(parameters.dividendYield)}</td>
      <td>
        {parameters.forcesVolatility && (
          <span className="parameters-badge">{t("parametersView.forcedVolatility")}</span>
        )}
        {parameters.forcesCarry && <span className="parameters-badge">{t("parametersView.forcedCarry")}</span>}
        {onTheMarket && t("parametersView.market")}
      </td>
      <td>
        {t(`parameters.origins.${parameters.origin}`, {
          author: parameters.changedBy,
          time: formatters.time.format(new Date(parameters.updatedAt)),
        })}
      </td>
      <td>
        {!onTheMarket && (
          <Button variant="outline" size="sm" disabled={release.isPending} onClick={() => release.mutate()}>
            {t("parameters.marks.backToMarket")}
          </Button>
        )}
      </td>
    </tr>
  );
}

export function ParametersAndMarksView({
  onOpenChain,
}: Readonly<{ onOpenChain?: ((chain: ChainSelection) => void) | undefined }> = {}) {
  const { t } = useTranslation();
  const reasonId = useId();
  const [reason, setReason] = useState("");
  const [expanded, setExpanded] = useState<string | null>(null);
  const parameters = useQuery({
    queryKey: allPricingParametersQueryKey,
    queryFn: () => readFromGateway<UnderlyingPricingParameters[]>(allPricingParametersPath),
  });
  const rows = bySymbol(parameters.data ?? []);
  return (
    <section className="parameters-view" aria-label={t("parametersView.title")}>
      <header className="parameters-view-header">
        <h2 className="panel-title">{t("parametersView.title")}</h2>
        <label className="parameters-view-reason" htmlFor={reasonId}>
          {t("parametersView.reasonForActions")}
          <Input id={reasonId} value={reason} maxLength={200} onChange={(event) => setReason(event.target.value)} />
        </label>
      </header>
      {parameters.isError && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("parametersView.unavailable")}
          hint={t("parametersView.unavailableHint")}
        />
      )}
      {!parameters.isError && rows.length === 0 && parameters.isLoading && (
        <LoadingState label={t("parametersView.loading")} />
      )}
      {!parameters.isError && rows.length === 0 && !parameters.isLoading && (
        <EmptyState
          icon={<SlidersHorizontalIcon size={18} />}
          title={t("parametersView.emptyTitle")}
          hint={t("parametersView.empty")}
        />
      )}
      {rows.length > 0 && (
        <>
          <table className="parameters-table">
            <caption className="sr-only">{t("parametersView.title")}</caption>
            <ColumnHeaders
              labels={[
                t("parametersView.underlying"),
                t("parameters.fields.volatility"),
                t("parameters.fields.riskFreeRate"),
                t("parameters.fields.dividendYield"),
                t("parametersView.source"),
                t("parametersView.changedBy"),
              ]}
            />
            <tbody>
              {rows.map((row) => (
                <UnderlyingParametersRow
                  key={row.underlyingSymbol}
                  parameters={row}
                  reason={reason}
                  isExpanded={expanded === row.underlyingSymbol}
                  onToggle={() => setExpanded((held) => (held === row.underlyingSymbol ? null : row.underlyingSymbol))}
                />
              ))}
            </tbody>
          </table>
          {expanded && <UnderlyingMarks underlyingSymbol={expanded} reason={reason} />}
          {expanded && <VolatilityTermStructure underlyingSymbol={expanded} onOpenChain={onOpenChain} />}
          {expanded && rows.find((row) => row.underlyingSymbol === expanded) && (
            <ExpiryHolds
              parameters={rows.find((row) => row.underlyingSymbol === expanded) as UnderlyingPricingParameters}
              reason={reason}
            />
          )}
        </>
      )}
      <AutoPricingRulesEditor />
      {rows.length > 0 && (
        <>
          <QuotingRulesComparison underlyingSymbols={rows.map((row) => row.underlyingSymbol)} />
          <QuotingRulesStudies underlyingSymbols={rows.map((row) => row.underlyingSymbol)} />
          <HedgeComparison underlyingSymbols={rows.map((row) => row.underlyingSymbol)} />
        </>
      )}
    </section>
  );
}
