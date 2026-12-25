import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CloudOffIcon } from "lucide-react";
import { type FormEvent, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ComparedRulesTable, SpreadChangeName } from "./ComparedRulesTable";
import { ComparedUnderlying, ComparisonField, SpreadChangeFields } from "./ComparisonFields";
import {
  firstStudyDraftOf,
  latestStudies,
  type QuotingRulesStudy,
  type QuotingRulesStudyDraft,
  quotingRulesStudiesQueryKey,
  quotingRulesStudyOf,
  type StudiedDay,
  spreadChangeOf,
  studiedDaysOf,
  studyFailureOf,
  studyQuotingRules,
  studyRefreshInMilliseconds,
} from "./studiedQuotingRules";

function StudiedDayRow({ day }: Readonly<{ day: StudiedDay }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <TableRow>
      <TableCell>
        {day.day}
        {day.isUnanswered && ` · ${t("quotingRulesStudy.unanswered")}`}
        {day.partsTooBusyToReplay > 0 && ` · ${t("quotingRulesStudy.tooBusy", { parts: day.partsTooBusyToReplay })}`}
      </TableCell>
      <TableCell>{day.isUnanswered ? "—" : day.recordedRequests - day.withoutATrade - day.withoutAMarket}</TableCell>
      {day.settings.map((compared, position) => (
        <TableCell key={position}>{formatters.amount.format(compared.edgeInDollars)}</TableCell>
      ))}
    </TableRow>
  );
}

function LatestStudy({ study }: Readonly<{ study: QuotingRulesStudy }>) {
  const { t } = useTranslation();
  const spreads = study.settings.map(({ rules, total }) => ({ spreadChange: spreadChangeOf(rules), compared: total }));
  return (
    <>
      <p className="comparison-period">
        {t("quotingRulesStudy.latest", {
          underlying: study.underlyingSymbol,
          first: study.firstDay,
          last: study.lastDay,
          studied: study.days.length,
          days: studiedDaysOf(study),
        })}
      </p>
      {!study.isFinished && <LoadingState label={t("quotingRulesStudy.underWay")} />}
      {study.days.length > 0 && (
        <>
          <ComparedRulesTable label={t("quotingRulesStudy.total")} spreads={spreads} />
          <Table className="desk-table text-xs" aria-label={t("quotingRulesStudy.byDay")}>
            <TableHeader>
              <TableRow>
                <TableHead>{t("quotingRulesStudy.day")}</TableHead>
                <TableHead>{t("quotingRulesStudy.replayed")}</TableHead>
                {spreads.map(({ spreadChange }) => (
                  <TableHead key={spreadChange}>
                    <SpreadChangeName spreadChange={spreadChange} />
                  </TableHead>
                ))}
              </TableRow>
            </TableHeader>
            <TableBody>
              {study.days.map((day) => (
                <StudiedDayRow key={day.day} day={day} />
              ))}
            </TableBody>
          </Table>
          <p className="comparison-note">{t("quotingRulesStudy.limits")}</p>
        </>
      )}
    </>
  );
}

export function QuotingRulesStudies({ underlyingSymbols }: Readonly<{ underlyingSymbols: readonly string[] }>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const desk = useDeskQuoteRequests();
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState(() => firstStudyDraftOf(underlyingSymbols[0] ?? "", clock.now()));
  const studies = useQuery({
    queryKey: quotingRulesStudiesQueryKey,
    queryFn: latestStudies,
    refetchInterval: ({ state }) => (state.data?.[0]?.isFinished === false ? studyRefreshInMilliseconds : false),
  });
  const latest = studies.data?.[0];
  const ask = useMutation({
    mutationFn: async (asked: QuotingRulesStudyDraft) => {
      const request = quotingRulesStudyOf(asked, await desk.describeAutoPricingRules(), clock.now());
      return typeof request === "string" ? { problem: request } : { study: await studyQuotingRules(request) };
    },
    onSuccess: ({ problem, study }) => {
      if (problem !== undefined) {
        toast.error(t(`quotingRulesStudy.problems.${problem}`));
        return;
      }
      queryClient.setQueryData<QuotingRulesStudy[]>(quotingRulesStudiesQueryKey, (held) => [study, ...(held ?? [])]);
    },
    onError: (error) => toast.error(t(`quotingRulesStudy.failures.${studyFailureOf(error)}`)),
  });
  const change = (changed: Partial<QuotingRulesStudyDraft>) => setDraft((held) => ({ ...held, ...changed }));
  const study = (event: FormEvent) => {
    event.preventDefault();
    ask.mutate(draft);
  };
  return (
    <section className="comparison" aria-label={t("quotingRulesStudy.title")}>
      <h3 className="provider-section-title">{t("quotingRulesStudy.title")}</h3>
      <p className="panel-hint">{t("quotingRulesStudy.hint")}</p>
      {studies.isError ? (
        <EmptyState
          icon={<CloudOffIcon size={18} />}
          title={t("quotingRulesStudy.unavailable")}
          hint={t("quotingRulesStudy.unavailableHint")}
        />
      ) : (
        <form className="comparison-form" onSubmit={study}>
          <ComparedUnderlying
            underlyingSymbols={underlyingSymbols}
            value={draft.underlyingSymbol}
            onChange={(underlyingSymbol) => change({ underlyingSymbol })}
          />
          <ComparisonField
            label={t("quotingRulesStudy.firstDay")}
            type="date"
            value={draft.firstDay}
            onChange={(firstDay) => change({ firstDay })}
          />
          <ComparisonField
            label={t("quotingRulesStudy.lastDay")}
            type="date"
            value={draft.lastDay}
            onChange={(lastDay) => change({ lastDay })}
          />
          <SpreadChangeFields
            spreadChanges={draft.spreadChanges}
            onChange={(spreadChanges) => change({ spreadChanges })}
          />
          <Button type="submit" size="sm" disabled={ask.isPending || latest?.isFinished === false}>
            {t("quotingRulesStudy.study")}
          </Button>
        </form>
      )}
      {latest && <LatestStudy study={latest} />}
    </section>
  );
}
