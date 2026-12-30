import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useQuery } from "@tanstack/react-query";
import { CloudOffIcon } from "lucide-react";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { startOfTheDay } from "../analysis/dayFigures";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { waterfallThrough } from "./bookRisk";
import { ExplainedResult } from "./ExplainedResult";
import type { DeskPosition } from "./positionMarks";
import {
  hedgeResultOf,
  type ResultReference,
  readResultReference,
  resultParts,
  resultReferenceKeyOf,
  resultSinceReferenceOf,
  valuationsOfTheBook,
} from "./resultSinceReference";
import { useChainsOfTheBook } from "./useChainsOfTheBook";
import { positionsRefreshInMilliseconds, useDeskPositions } from "./useDeskPositions";

addCockpitViewMessages();

function keptReference(underlyingSymbol: string, dayStart: number): ResultReference | null {
  try {
    return readResultReference(window.localStorage.getItem(resultReferenceKeyOf(underlyingSymbol)), dayStart);
  } catch {
    return null;
  }
}

function keepReference(underlyingSymbol: string, reference: ResultReference) {
  try {
    window.localStorage.setItem(resultReferenceKeyOf(underlyingSymbol), JSON.stringify(reference));
  } catch {
    return;
  }
}

function useHedgeResult(underlyingSymbol: string, dayStart: number) {
  const client = useDeskQuoteRequests();
  const { data, isError, isLoading } = useQuery({
    queryKey: ["hedge-result", dayStart],
    queryFn: () => client.describeHedgeResult(dayStart),
    refetchInterval: positionsRefreshInMilliseconds,
  });
  return { hedges: hedgeResultOf(isError ? null : (data ?? null), underlyingSymbol), isLoading };
}

function ResultOf({
  underlyingSymbol,
  positions,
  dayStart,
}: Readonly<{ underlyingSymbol: string; positions: readonly DeskPosition[]; dayStart: number }>) {
  const { t } = useTranslation();
  const now = useDeskClock().now();
  const { hedges, isLoading } = useHedgeResult(underlyingSymbol, dayStart);
  const { held, valued, feeds } = useChainsOfTheBook(underlyingSymbol, positions, now);
  const [reference, setReference] = useState(() => keptReference(underlyingSymbol, dayStart));
  const ofTheUnderlying = positions.filter((position) => position.underlyingSymbol === underlyingSymbol);
  const chains = valuationsOfTheBook(valued);
  const isReady = !isLoading && valued.length === held.length;
  const takeReference = () => {
    const taken = { takenAt: now, dayStart, positions: ofTheUnderlying, chains, hedges };
    keepReference(underlyingSymbol, taken);
    setReference(taken);
  };
  useEffect(() => {
    if (isReady && !reference) {
      takeReference();
    }
  });
  if (!isReady || !reference) {
    return (
      <>
        {feeds}
        <p className="panel-hint">{t("positions.ladder.waiting")}</p>
      </>
    );
  }
  const result = resultSinceReferenceOf(reference, ofTheUnderlying, chains, hedges);
  return (
    <>
      {feeds}
      <ExplainedResult
        steps={waterfallThrough(resultParts, result)}
        amounts={result}
        since={reference.takenAt}
        onNewReference={takeReference}
      >
        {!result.areHedgesKnown && (
          <p className="panel-hint" role="status">
            {t("positions.explain.withoutHedges")}
          </p>
        )}
        {result.optionsNotMeasured > 0 && (
          <p className="panel-hint" role="status">
            {t("positions.explain.notMeasured", { count: result.optionsNotMeasured })}
          </p>
        )}
        <p className="panel-hint">{t("positions.explain.meaning")}</p>
      </ExplainedResult>
    </>
  );
}

export function BookResult({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const dayStart = startOfTheDay(useDeskClock().now());
  const { data, isError, isLoading } = useDeskPositions();
  if (isError) {
    return (
      <EmptyState
        tone="error"
        icon={<CloudOffIcon size={18} />}
        title={t("positions.unavailable")}
        hint={t("positions.unavailableHint", { seconds: positionsRefreshInMilliseconds / 1_000 })}
      />
    );
  }
  if (isLoading) {
    return <LoadingState label={t("positions.loading")} />;
  }
  return (
    <ResultOf
      key={`${underlyingSymbol}|${dayStart}`}
      underlyingSymbol={underlyingSymbol}
      positions={data ?? []}
      dayStart={dayStart}
    />
  );
}
