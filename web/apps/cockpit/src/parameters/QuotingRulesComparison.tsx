import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useMutation } from "@tanstack/react-query";
import { HistoryIcon } from "lucide-react";
import { type FormEvent, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { ComparedRulesTable } from "./ComparedRulesTable";
import { ComparedUnderlying, ComparisonField, SpreadChangeFields } from "./ComparisonFields";
import { comparisonFailureOf } from "./hedgeComparisons";
import {
  compareQuotingRules,
  firstQuotingRulesDraftOf,
  type QuotingRulesComparisonDraft,
  type QuotingRulesComparison as QuotingRulesReport,
  quotingRulesComparisonOf,
} from "./quotingRulesComparisons";

function QuotingRulesReportTable({
  report,
  spreadChanges,
}: Readonly<{ report: QuotingRulesReport; spreadChanges: readonly number[] }>) {
  const { t } = useTranslation();
  const counted = t("quotingRulesComparison.counted", {
    recorded: report.recordedRequests,
    replayed: report.replayedRequests,
    untraded: report.withoutATrade,
    unquoted: report.withoutAMarket,
  });
  if (report.replayedRequests === 0) {
    return (
      <EmptyState icon={<HistoryIcon size={18} />} title={t("quotingRulesComparison.nothingToReplay")} hint={counted} />
    );
  }
  return (
    <>
      <p className="comparison-period">{counted}</p>
      <ComparedRulesTable
        label={t("quotingRulesComparison.report")}
        spreads={report.settings.map((compared, index) => ({ spreadChange: spreadChanges[index] ?? 0, compared }))}
      />
      <p className="comparison-note">{t("quotingRulesComparison.limits")}</p>
    </>
  );
}

export function QuotingRulesComparison({ underlyingSymbols }: Readonly<{ underlyingSymbols: readonly string[] }>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const desk = useDeskQuoteRequests();
  const [draft, setDraft] = useState(() => firstQuotingRulesDraftOf(underlyingSymbols[0] ?? "", clock.now()));
  const comparison = useMutation({
    mutationFn: async (asked: QuotingRulesComparisonDraft) => {
      const request = quotingRulesComparisonOf(asked, await desk.describeAutoPricingRules(), clock.now());
      return typeof request === "string"
        ? { problem: request }
        : { report: await compareQuotingRules(request), spreadChanges: request.spreadChanges };
    },
    onSuccess: ({ problem }) => {
      if (problem !== undefined) {
        toast.error(t(`quotingRulesComparison.problems.${problem}`));
      }
    },
    onError: (error) => toast.error(t(`quotingRulesComparison.failures.${comparisonFailureOf(error)}`)),
  });
  const change = (changed: Partial<QuotingRulesComparisonDraft>) => setDraft((held) => ({ ...held, ...changed }));
  const compare = (event: FormEvent) => {
    event.preventDefault();
    comparison.mutate(draft);
  };
  return (
    <section className="comparison" aria-label={t("quotingRulesComparison.title")}>
      <h3 className="provider-section-title">{t("quotingRulesComparison.title")}</h3>
      <p className="panel-hint">{t("quotingRulesComparison.hint")}</p>
      <form className="comparison-form" onSubmit={compare}>
        <ComparedUnderlying
          underlyingSymbols={underlyingSymbols}
          value={draft.underlyingSymbol}
          onChange={(underlyingSymbol) => change({ underlyingSymbol })}
        />
        <ComparisonField
          label={t("hedgeComparison.start")}
          type="datetime-local"
          value={draft.startsAt}
          onChange={(startsAt) => change({ startsAt })}
        />
        <ComparisonField
          label={t("quotingRulesComparison.duration")}
          value={draft.durationInHours}
          onChange={(durationInHours) => change({ durationInHours })}
        />
        <SpreadChangeFields
          spreadChanges={draft.spreadChanges}
          onChange={(spreadChanges) => change({ spreadChanges })}
        />
        <Button type="submit" size="sm" disabled={comparison.isPending}>
          {t("hedgeComparison.compare")}
        </Button>
      </form>
      {comparison.isPending && <LoadingState label={t("hedgeComparison.running")} />}
      {comparison.data?.report && (
        <QuotingRulesReportTable report={comparison.data.report} spreadChanges={comparison.data.spreadChanges} />
      )}
    </section>
  );
}
