import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { type DeskPosition, deskPositionsPath } from "../positions/positionMarks";
import { limitNamesOf } from "../quotes/limitUsage";
import { type ClientProfitLine, clientProfitsBetweenPath } from "./clientProfits";
import {
  type DayFigures,
  dayFiguresOf,
  hedgesKeptByTheDesk,
  type ReportSection,
  reportCsvOf,
  reportFileNameOf,
  startOfTheDay,
} from "./dayFigures";
import { deskResultBetweenPath, type UnderlyingResult } from "./deskResult";
import { mostRequestsAnalysed, type SettledRequest, settledRequestsSincePath } from "./settledRequests";
import "./DayReport.css";

addCockpitViewMessages();

const byteOrderMark = "\uFEFF";

function useDayFigures() {
  const clock = useDeskClock();
  const desk = useDeskQuoteRequests();
  return useQuery({
    queryKey: ["day-report"],
    queryFn: async () => {
      const now = clock.now();
      const dayStart = startOfTheDay(now);
      const [requests, profits, positions, results, quoting, valueAtRisk, hedgeResult] = await Promise.all([
        readFromGateway<SettledRequest[]>(settledRequestsSincePath(dayStart)),
        readFromGateway<ClientProfitLine[]>(clientProfitsBetweenPath(dayStart, now)),
        readFromGateway<DeskPosition[]>(deskPositionsPath()),
        readFromGateway<UnderlyingResult[]>(deskResultBetweenPath(dayStart, now)).catch(() => null),
        desk.describeDesk(),
        desk.describeValueAtRisk().catch(() => null),
        desk.describeHedgeResult(dayStart).catch(() => null),
      ]);
      const readings = { requests, profits, positions, results, desk: quoting, valueAtRisk, hedgeResult };
      return { drawnUpAt: now, figures: dayFiguresOf(readings, dayStart) };
    },
  });
}

function useReportSections() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const unknown = t("dayReport.unknown");
  const count = (value: number) => formatters.amount.format(value);
  const dollars = (value: number | null) =>
    value === null ? unknown : formatters.amount.format(Math.round(value) || 0);
  return (figures: DayFigures): ReportSection[] => [
    {
      title: t("dayReport.sections.requests"),
      lines: [
        { label: t("dayReport.lines.settled"), value: count(figures.settled) },
        { label: t("dayReport.lines.traded"), value: count(figures.traded) },
        {
          label: t("dayReport.lines.hitRatio"),
          value: figures.hitRatio === null ? "—" : formatters.percent.format(figures.hitRatio),
        },
      ],
    },
    {
      title: t("dayReport.sections.result"),
      lines: [
        { label: t("dayReport.lines.withHedges"), value: dollars(figures.resultWithHedges) },
        { label: t("dayReport.lines.sinceTheMorning"), value: dollars(figures.result?.amount ?? null) },
        { label: t("dayReport.lines.hedgeResult"), value: dollars(figures.hedgeResult) },
        {
          label: t("dayReport.lines.optionsMeasured"),
          value: figures.result
            ? `${count(figures.result.optionsMeasured)} / ${count(figures.result.options)}`
            : unknown,
        },
        { label: t("dayReport.lines.margin"), value: dollars(figures.margin) },
        { label: t("dayReport.lines.marketMove"), value: dollars(figures.marketMove) },
        { label: t("dayReport.lines.measured"), value: `${count(figures.measuredTrades)} / ${count(figures.trades)}` },
        { label: t("dayReport.lines.realized"), value: dollars(figures.realized) },
      ],
    },
    {
      title: t("dayReport.sections.hedges"),
      lines: [
        { label: t("dayReport.lines.hedgesSent"), value: count(figures.hedges) },
        { label: t("dayReport.lines.hedgeFees"), value: dollars(figures.hedgeFees) },
      ],
    },
    {
      title: t("dayReport.sections.risk"),
      lines: [
        ...figures.limits.map((limit) => ({
          label: t(`riskStrip.${limit.label}`, limitNamesOf(limit, formatters.expiry)),
          value: `${dollars(limit.held)} / ${dollars(limit.limit)} (${formatters.percent.format(limit.share)})`,
        })),
        { label: t("dayReport.lines.valueAtRisk"), value: dollars(figures.valueAtRisk) },
      ],
    },
    {
      title: t("dayReport.sections.incidents"),
      lines: [
        { label: t("dayReport.lines.rejected"), value: count(figures.rejected) },
        { label: t("dayReport.lines.limitsClose"), value: count(figures.limitsClose) },
        ...(figures.haltedSince === null
          ? []
          : [
              {
                label: t("dayReport.lines.halted"),
                value: formatters.time.format(figures.haltedSince),
              },
            ]),
        ...figures.liftedHalts.map((halt) => ({
          label: t("dayReport.lines.liftedHalt", {
            from: formatters.time.format(halt.HaltedAtUnixMilliseconds),
            to: formatters.time.format(halt.LiftedAtUnixMilliseconds),
          }),
          value: t("dayReport.liftedHalt", { reason: halt.Reason, haltedBy: halt.HaltedBy, liftedBy: halt.LiftedBy }),
        })),
      ],
    },
  ];
}

function downloadReport(sections: readonly ReportSection[], drawnUpAt: number) {
  const link = document.createElement("a");
  link.href = URL.createObjectURL(new Blob([byteOrderMark, reportCsvOf(sections)], { type: "text/csv;charset=utf-8" }));
  link.download = reportFileNameOf(drawnUpAt);
  link.click();
  URL.revokeObjectURL(link.href);
}

export function DayReport() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const sectionsOf = useReportSections();
  const report = useDayFigures();
  if (report.isPending) {
    return <LoadingState label={t("dayReport.loading")} />;
  }
  if (!report.data) {
    return <p role="alert">{t("dayReport.unavailable")}</p>;
  }
  const { figures, drawnUpAt } = report.data;
  const sections = sectionsOf(figures);
  return (
    <div className="day-report">
      <div className="day-report-actions">
        <span className="panel-hint">{t("dayReport.since", { time: formatters.time.format(drawnUpAt) })}</span>
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={report.isFetching}
          onClick={() => void report.refetch()}
        >
          {t("dayReport.renew")}
        </Button>
        <Button type="button" size="sm" variant="outline" onClick={() => downloadReport(sections, drawnUpAt)}>
          {t("dayReport.download")}
        </Button>
      </div>
      <div className="day-report-sections">
        {sections.map((section) => (
          <section key={section.title} aria-label={section.title}>
            <h3 className="panel-title">{section.title}</h3>
            <dl>
              {section.lines.map((line) => (
                <div key={line.label}>
                  <dt>{line.label}</dt>
                  <dd>{line.value}</dd>
                </div>
              ))}
            </dl>
          </section>
        ))}
      </div>
      {figures.isTruncated && <p className="panel-hint">{t("dayReport.truncated", { count: mostRequestsAnalysed })}</p>}
      <p className="panel-hint">{t("dayReport.hint", { count: hedgesKeptByTheDesk })}</p>
    </div>
  );
}
