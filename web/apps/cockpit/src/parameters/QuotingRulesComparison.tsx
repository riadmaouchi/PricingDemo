import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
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
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ComparedUnderlying, ComparisonField } from "./ComparisonFields";
import { comparisonFailureOf } from "./hedgeComparisons";
import {
  type ComparedQuotingRules,
  compareQuotingRules,
  firstQuotingRulesDraftOf,
  type QuotingRulesComparisonDraft,
  type QuotingRulesComparison as QuotingRulesReport,
  quotingRulesComparisonOf,
} from "./quotingRulesComparisons";

const followedHorizonInMilliseconds = 60_000;

const columns = ["setting", "trades", "hitRatio", "edge", "markOut", "refused", "partial", "peakDelta"] as const;

function ComparedRulesRow({
  spreadChange,
  compared,
}: Readonly<{ spreadChange: number; compared: ComparedQuotingRules }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const markOut = compared.markOuts.find((line) => line.horizonInMilliseconds === followedHorizonInMilliseconds);
  return (
    <TableRow>
      <TableCell>
        {spreadChange === 0
          ? t("quotingRulesComparison.inForce")
          : t("quotingRulesComparison.spreadChange", { change: formatters.ticks.format(spreadChange) })}
      </TableCell>
      <TableCell>{compared.trades}</TableCell>
      <TableCell>{compared.hitRatio === null ? "—" : formatters.percent.format(compared.hitRatio)}</TableCell>
      <TableCell>{formatters.amount.format(compared.edgeInDollars)}</TableCell>
      <TableCell>{markOut === undefined ? "—" : formatters.amount.format(markOut.dollars)}</TableCell>
      <TableCell>{compared.refusedHits}</TableCell>
      <TableCell>{compared.partialFills}</TableCell>
      <TableCell>{formatters.compactAmount.format(compared.peakDollarDelta)}</TableCell>
    </TableRow>
  );
}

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
      <Table className="desk-table text-xs" aria-label={t("quotingRulesComparison.report")}>
        <TableHeader>
          <TableRow>
            {columns.map((column) => (
              <TableHead key={column}>{t(`quotingRulesComparison.columns.${column}`)}</TableHead>
            ))}
          </TableRow>
        </TableHeader>
        <TableBody>
          {report.settings.map((compared, index) => {
            const spreadChange = spreadChanges[index] ?? 0;
            return <ComparedRulesRow key={spreadChange} spreadChange={spreadChange} compared={compared} />;
          })}
        </TableBody>
      </Table>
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
        {draft.spreadChanges.map((typed, position) => {
          const label = t("quotingRulesComparison.change", { index: position + 1 });
          return (
            <ComparisonField
              key={label}
              label={label}
              value={typed}
              onChange={(value) =>
                change({ spreadChanges: draft.spreadChanges.map((held, index) => (index === position ? value : held)) })
              }
            />
          );
        })}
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
