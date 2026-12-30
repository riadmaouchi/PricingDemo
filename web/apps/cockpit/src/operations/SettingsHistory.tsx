import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { expiryNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { useQueries, useQuery } from "@tanstack/react-query";
import { CloudOffIcon, HistoryIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import {
  describeDeskMarks,
  deskMarksQueryKey,
  usePricingParameters,
  usePricingParametersRevisions,
} from "../chains/pricingParameters";
import { type SettingsChange, settingsChangesOf } from "./settingsChanges";
import "./SettingsHistory.css";

const underlyingsPath = "/api/instruments/underlyings?limit=100";

type ReadMarks = typeof describeDeskMarks;

function useSettingsChanges(underlyingSymbol: string, readMarks: ReadMarks) {
  const parameters = usePricingParameters(underlyingSymbol);
  const revisions = usePricingParametersRevisions(underlyingSymbol, parameters.data?.version);
  const expiries = useQuery({
    queryKey: ["expiries", underlyingSymbol],
    queryFn: () =>
      readFromGateway<string[]>(`/api/instruments/underlyings/${encodeURIComponent(underlyingSymbol)}/expiries`),
  });
  const marks = useQueries({
    queries: (expiries.data ?? []).map((expiryDate) => ({
      queryKey: deskMarksQueryKey(underlyingSymbol, expiryDate),
      queryFn: () => readMarks(underlyingSymbol, expiryDate),
    })),
  });
  const missesParameters = parameters.isError || revisions.isError;
  const missesMarks = expiries.isError || marks.some((ofExpiry) => ofExpiry.isError);
  return {
    changes: settingsChangesOf(
      revisions.data ?? [],
      marks.flatMap((ofExpiry) => (ofExpiry.data ? [ofExpiry.data] : [])),
    ),
    isReading:
      (!missesParameters && revisions.data === undefined) ||
      expiries.isPending ||
      marks.some((ofExpiry) => ofExpiry.isPending),
    missesParameters,
    missesMarks,
  };
}

function ChangedValues({ change }: Readonly<{ change: SettingsChange }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (change.kind === "marks") {
    return t("parameters.marks.summary", {
      atTheMoney: formatters.volatilityPoints.format(change.atTheMoneyShift),
      skew: formatters.volatilityPoints.format(change.skewShift),
    });
  }
  const { volatility, riskFreeRate, dividendYield, forcesVolatility, forcesCarry } = change.revision;
  return (
    <>
      {t("operations.history.values", {
        volatility: formatters.volatility.format(volatility),
        rate: formatters.rate.format(riskFreeRate),
        dividend: formatters.rate.format(dividendYield),
      })}
      {forcesVolatility && <span className="settings-history-held">{t("parametersView.forcedVolatility")}</span>}
      {forcesCarry && <span className="settings-history-held">{t("parametersView.forcedCarry")}</span>}
    </>
  );
}

function ChangesTable({ changes }: Readonly<{ changes: readonly SettingsChange[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <Table className="desk-table text-xs" aria-label={t("operations.history.title")}>
      <TableHeader>
        <TableRow>
          <TableHead>{t("operations.history.at")}</TableHead>
          <TableHead>{t("parametersView.changedBy")}</TableHead>
          <TableHead>{t("operations.history.setting")}</TableHead>
          <TableHead>{t("operations.history.changedTo")}</TableHead>
          <TableHead>{t("parametersView.reason")}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {changes.map((change) => (
          <TableRow key={change.key}>
            <TableCell>
              <time dateTime={new Date(change.at).toISOString()}>{formatters.appointment.format(change.at)}</time>
            </TableCell>
            <TableCell>{change.by}</TableCell>
            <TableCell>
              {change.kind === "marks"
                ? t("operations.history.marksOf", { expiry: expiryNameOf(change.expiryDate, formatters) })
                : t("operations.history.parameters")}
            </TableCell>
            <TableCell>
              <ChangedValues change={change} />
            </TableCell>
            <TableCell className="settings-history-reason">{change.reason ?? "—"}</TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  );
}

function Changes({ underlyingSymbol, readMarks }: Readonly<{ underlyingSymbol: string; readMarks: ReadMarks }>) {
  const { t } = useTranslation();
  const { changes, isReading, missesParameters, missesMarks } = useSettingsChanges(underlyingSymbol, readMarks);
  if (missesParameters && missesMarks) {
    return (
      <EmptyState
        tone="error"
        icon={<CloudOffIcon size={18} />}
        title={t("operations.history.unavailable")}
        hint={t("parametersView.unavailableHint")}
      />
    );
  }
  return (
    <>
      {(missesParameters || missesMarks) && (
        <p className="settings-history-missing" role="status">
          {t(missesParameters ? "operations.history.withoutParameters" : "operations.history.withoutMarks")}
        </p>
      )}
      {changes.length > 0 && (
        <div className="settings-history-changes">
          <ChangesTable changes={changes} />
        </div>
      )}
      {changes.length === 0 && isReading && <LoadingState label={t("operations.history.loading")} />}
      {changes.length === 0 && !isReading && (
        <EmptyState
          icon={<HistoryIcon size={18} />}
          title={t("operations.history.none")}
          hint={t("operations.history.noneHint")}
        />
      )}
    </>
  );
}

export function SettingsHistory({
  underlyingSymbol,
  readMarks = describeDeskMarks,
}: Readonly<{ underlyingSymbol: string; readMarks?: ReadMarks }>) {
  const { t } = useTranslation();
  const [chosen, setChosen] = useState(underlyingSymbol);
  const underlyings = useQuery({
    queryKey: ["underlyings", "all"],
    queryFn: () => readFromGateway<string[]>(underlyingsPath),
    staleTime: 60_000,
  });
  const offered = [...new Set([chosen, ...(underlyings.data ?? [])])].sort((left, right) => left.localeCompare(right));
  return (
    <section className="settings-history" aria-label={t("operations.history.title")}>
      <label className="settings-history-underlying">
        {t("parametersView.underlying")}
        <select value={chosen} onChange={(event) => setChosen(event.target.value)}>
          {offered.map((symbol) => (
            <option key={symbol}>{symbol}</option>
          ))}
        </select>
      </label>
      <Changes underlyingSymbol={chosen} readMarks={readMarks} />
      <p className="panel-hint">{t("operations.history.whereToChange")}</p>
    </section>
  );
}
