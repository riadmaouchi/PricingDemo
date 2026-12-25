import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { signedValueClassOf } from "@pricing/desk-kit/shell/signedValueClass";
import { useQuery } from "@tanstack/react-query";
import { type Row, type SortingState, useTable } from "@tanstack/react-table";
import { CloudOffIcon, TableIcon } from "lucide-react";
import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { ExplorationFrame } from "./ExplorationFrame";
import { useRequestExploration } from "./requestExploration";
import { type RequestMeasure, requestColumns, requestMeasures, requestTableFeatures } from "./requestTable";
import {
  type AnalysedRequest,
  type AnalysisDimension,
  analysedRequestOf,
  analysisDimensions,
  analysisPeriodsInDays,
  mostRequestsAnalysed,
  readSettledRequests,
} from "./settledRequests";
import "./RequestPivot.css";

addCockpitViewMessages();

const refreshIntervalInMilliseconds = 60_000;
const mostRequestedFirst: SortingState = [{ id: "requests", desc: true }];

type RequestGroup = Row<typeof requestTableFeatures, AnalysedRequest>;

function useGroupName(): (dimension: AnalysisDimension, value: string) => string {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (dimension, value) => {
    if (value === "") {
      return "—";
    }
    if (dimension === "expiry") {
      return formatters.expiry.format(new Date(`${value}T00:00:00Z`));
    }
    if (dimension === "outcome") {
      return t(`requestAnalysis.outcomes.${value as AnalysedRequest["outcome"]}`);
    }
    return dimension === "client" ? value.slice(0, 8) : value;
  };
}

function MeasureCell({ group, measure }: Readonly<{ group: RequestGroup; measure: RequestMeasure }>) {
  const formatters = useDeskFormatters();
  const value = group.getValue<number | null>(measure);
  if (value === null) {
    return <TableCell className="text-right">—</TableCell>;
  }
  if (measure === "hitRatio") {
    return <TableCell className="text-right">{formatters.percent.format(value)}</TableCell>;
  }
  return measure === "markOut" ? (
    <TableCell className={`text-right ${signedValueClassOf(value) ?? ""}`}>{formatters.price.format(value)}</TableCell>
  ) : (
    <TableCell className="text-right">{formatters.amount.format(value)}</TableCell>
  );
}

function DimensionChoice({
  label,
  value,
  choices,
  onChoose,
}: Readonly<{
  label: string;
  value: string;
  choices: readonly { value: string; label: string }[];
  onChoose: (value: string) => void;
}>) {
  return (
    <label className="request-pivot-choice">
      {label}
      <select value={value} onChange={(event) => onChoose(event.target.value)}>
        {choices.map((choice) => (
          <option key={choice.value} value={choice.value}>
            {choice.label}
          </option>
        ))}
      </select>
    </label>
  );
}

function PivotTable({
  requests,
  grouping,
}: Readonly<{ requests: AnalysedRequest[]; grouping: readonly AnalysisDimension[] }>) {
  const { t } = useTranslation();
  const groupName = useGroupName();
  const [sorting, setSorting] = useState<SortingState>(mostRequestedFirst);
  const table = useTable({
    features: requestTableFeatures,
    columns: requestColumns,
    data: requests,
    state: { grouping: [...grouping], sorting },
    onSortingChange: setSorting,
    enableSortingRemoval: false,
    getRowId: (request) => request.requestId,
  });
  const sorted = sorting[0];
  const groups = table
    .getSortedRowModel()
    .rows.flatMap((group) => [group, ...group.subRows.filter((inner) => inner.getIsGrouped())]);
  return (
    <Table className="desk-table text-xs" aria-label={t("requestAnalysis.title")}>
      <TableHeader>
        <TableRow>
          <TableHead>{grouping.map((dimension) => t(`requestAnalysis.dimensions.${dimension}`)).join(" › ")}</TableHead>
          {requestMeasures.map((measure) => {
            const isSorted = sorted?.id === measure;
            const direction = sorted?.desc ? "descending" : "ascending";
            return (
              <TableHead key={measure} className="text-right" aria-sort={isSorted ? direction : "none"}>
                <button
                  type="button"
                  className="request-pivot-sort"
                  data-sorted={isSorted ? direction : undefined}
                  onClick={() => table.getColumn(measure)?.toggleSorting()}
                >
                  {t(`requestAnalysis.measures.${measure}`)}
                </button>
              </TableHead>
            );
          })}
        </TableRow>
      </TableHeader>
      <TableBody>
        {groups.map((group) => {
          const dimension = grouping[group.depth];
          return (
            <TableRow key={group.id} data-level={group.depth}>
              <TableCell className="request-pivot-group">
                {dimension && groupName(dimension, group.getValue<string>(dimension))}
              </TableCell>
              {requestMeasures.map((measure) => (
                <MeasureCell key={measure} group={group} measure={measure} />
              ))}
            </TableRow>
          );
        })}
      </TableBody>
    </Table>
  );
}

export function RequestPivot() {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const [days, setDays] = useState<number>(7);
  const [first, setFirst] = useState<AnalysisDimension>("client");
  const [isExploring, setIsExploring] = useState(false);
  const [second, setSecond] = useState<AnalysisDimension | "">("underlying");
  const settled = useQuery({
    queryKey: ["settled-requests", days],
    queryFn: () => readSettledRequests(clock.now(), days),
    refetchInterval: refreshIntervalInMilliseconds,
  });
  const requests = useMemo(() => (settled.data ?? []).map(analysedRequestOf), [settled.data]);
  const exploration = useRequestExploration(requests);
  const grouping = second === "" || second === first ? [first] : [first, second];
  const dimensions = analysisDimensions.map((dimension) => ({
    value: dimension as string,
    label: t(`requestAnalysis.dimensions.${dimension}`),
  }));
  return (
    <div className="request-pivot">
      <div className="request-pivot-choices">
        <DimensionChoice
          label={t("requestAnalysis.groupBy")}
          value={first}
          choices={dimensions}
          onChoose={(value) => setFirst(value as AnalysisDimension)}
        />
        <DimensionChoice
          label={t("requestAnalysis.thenBy")}
          value={second === first ? "" : second}
          choices={[
            { value: "", label: t("requestAnalysis.nothing") },
            ...dimensions.filter((dimension) => dimension.value !== first),
          ]}
          onChoose={(value) => setSecond(value as AnalysisDimension | "")}
        />
        <DimensionChoice
          label={t("requestAnalysis.period")}
          value={String(days)}
          choices={analysisPeriodsInDays.map((period) => ({
            value: String(period),
            label: t("requestAnalysis.days", { count: period }),
          }))}
          onChoose={(value) => setDays(Number(value))}
        />
        <Button
          type="button"
          variant="outline"
          size="xs"
          aria-pressed={isExploring}
          onClick={() => setIsExploring((explored) => !explored)}
        >
          {t("requestAnalysis.explore")}
        </Button>
      </div>
      {settled.isPending && <LoadingState label={t("requestAnalysis.loading")} />}
      {settled.isError && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("requestAnalysis.unavailable")}
          hint={t("requestAnalysis.unavailableHint")}
        />
      )}
      {settled.data && requests.length === 0 && (
        <EmptyState
          icon={<TableIcon size={18} />}
          title={t("requestAnalysis.empty")}
          hint={t("requestAnalysis.emptyHint")}
        />
      )}
      {requests.length > 0 && <PivotTable requests={requests} grouping={grouping} />}
      {isExploring && settled.data && <ExplorationFrame exploration={exploration} />}
      {requests.length >= mostRequestsAnalysed && (
        <p className="panel-hint" role="status">
          {t("requestAnalysis.onlyTheLatest", { count: mostRequestsAnalysed })}
        </p>
      )}
    </div>
  );
}
