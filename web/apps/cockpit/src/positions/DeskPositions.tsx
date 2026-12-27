import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { signedValueClassOf } from "@pricing/desk-kit/shell/signedValueClass";
import { useQuery } from "@tanstack/react-query";
import { BriefcaseIcon, CloudOffIcon } from "lucide-react";
import { Fragment, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { BookRiskLadder } from "./BookRiskLadder";
import { bookExpiriesOf, waterfallOf } from "./bookRisk";
import { DeskStressPanel } from "./DeskStressPanel";
import "./ProfitAndLossParts.css";
import {
  type DeskPosition,
  deskGreeksOf,
  deskPositionsPath,
  groupedByChain,
  isExpiredPosition,
  type ProfitAndLossExplain,
  positionMarksOf,
  positionSectionsOf,
  profitAndLossExplainOf,
  unrealizedProfitAndLossOf,
  type ValuationPoint,
  valuationPointOf,
} from "./positionMarks";
import { ValueAtRiskPanel } from "./ValueAtRiskPanel";
import { WhatIfPanel } from "./WhatIfPanel";

addCockpitViewMessages();

const refreshIntervalInMilliseconds = 3_000;

function positionStateOf(netQuantity: number, isExpired: boolean): "flat" | "expired" | "open" {
  if (netQuantity === 0) {
    return "flat";
  }
  return isExpired ? "expired" : "open";
}

function PositionsTable({
  title,
  positions,
  board,
  now,
}: Readonly<{
  title: string;
  positions: DeskPosition[];
  board: TraderBoard | null;
  now: number;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const amount = (value: number) => (Number.isFinite(value) ? formatters.price.format(value) : "—");
  return (
    <Table className="desk-table text-xs" aria-label={title}>
      <TableHeader>
        <TableRow>
          <TableHead>{t("positions.option")}</TableHead>
          <TableHead className="text-right">{t("positions.netQuantity")}</TableHead>
          <TableHead className="text-right">{t("positions.averageOpenPrice")}</TableHead>
          <TableHead className="text-right">{t("positions.market")}</TableHead>
          <TableHead className="text-right">{t("positions.deskFair")}</TableHead>
          <TableHead className="text-right">{t("positions.unrealizedAtMarket")}</TableHead>
          <TableHead className="text-right">{t("positions.unrealized")}</TableHead>
          <TableHead className="text-right">{t("positions.realized")}</TableHead>
          <TableHead className="text-right">{t("positions.trades")}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {groupedByChain(positions).map((group) => {
          const unrealizedOfGroup = group.positions
            .map((position) => unrealizedProfitAndLossOf(position, positionMarksOf(board, position.optionId).deskFair))
            .filter(Number.isFinite)
            .reduce((total, value) => total + value, 0);
          const isMarked = group.positions.some((position) =>
            Number.isFinite(positionMarksOf(board, position.optionId).deskFair),
          );
          return (
            <Fragment key={`${group.underlyingSymbol}|${group.expiryDate}`}>
              <TableRow className="positions-group">
                <TableCell colSpan={6}>
                  {group.underlyingSymbol} {describeExpiry(group.expiryDate, formatters.expiry)} ·{" "}
                  {t("positions.count", { count: group.positions.length })}
                </TableCell>
                <TableCell className={`text-right ${isMarked ? (signedValueClassOf(unrealizedOfGroup) ?? "") : ""}`}>
                  {isMarked ? amount(unrealizedOfGroup) : "—"}
                </TableCell>
                <TableCell colSpan={2} />
              </TableRow>
              {group.positions.map((position) => {
                const isExpired = isExpiredPosition(position, now);
                const marks = positionMarksOf(board, position.optionId);
                const unrealized = unrealizedProfitAndLossOf(position, marks.deskFair);
                const unrealizedAtMarket = unrealizedProfitAndLossOf(position, marks.market);
                return (
                  <TableRow key={position.optionId} data-state={positionStateOf(position.netQuantity, isExpired)}>
                    <TableCell className="whitespace-nowrap">
                      {optionNameOf(position, formatters)}
                      {isExpired && position.netQuantity !== 0 && (
                        <span className="position-expired"> {t("positions.expired")}</span>
                      )}
                    </TableCell>
                    <TableCell className={`text-right ${signedValueClassOf(position.netQuantity) ?? ""}`}>
                      {formatters.amount.format(position.netQuantity)}
                    </TableCell>
                    <TableCell className="text-right">
                      {position.netQuantity === 0 ? "—" : amount(position.averageOpenPrice)}
                    </TableCell>
                    <TableCell className="text-right">{amount(marks.market)}</TableCell>
                    <TableCell className="text-right">{amount(marks.deskFair)}</TableCell>
                    <TableCell className={`text-right ${signedValueClassOf(unrealizedAtMarket) ?? ""}`}>
                      {amount(unrealizedAtMarket)}
                    </TableCell>
                    <TableCell className={`text-right ${signedValueClassOf(unrealized) ?? ""}`}>
                      {amount(unrealized)}
                    </TableCell>
                    <TableCell className={`text-right ${signedValueClassOf(position.realizedProfitAndLoss) ?? ""}`}>
                      {amount(position.realizedProfitAndLoss)}
                    </TableCell>
                    <TableCell className="text-right">{position.tradeCount}</TableCell>
                  </TableRow>
                );
              })}
            </Fragment>
          );
        })}
      </TableBody>
    </Table>
  );
}

function ProfitAndLossExplainPanel({
  explain,
  since,
  onNewReference,
}: Readonly<{ explain: ProfitAndLossExplain; since: number; onNewReference: () => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const steps = waterfallOf(explain);
  return (
    <section className="desk-explain" aria-label={t("positions.explain.title")}>
      <header className="desk-explain-header">
        <h3 className="provider-section-title">
          {t("positions.explain.title")} · {t("positions.explain.since", { time: formatters.time.format(since) })}
        </h3>
        <button type="button" className="desk-explain-reset" onClick={onNewReference}>
          {t("positions.explain.newReference")}
        </button>
      </header>
      <dl className="desk-explain-parts">
        {steps.map((step) => (
          <div
            key={step.part}
            className={`desk-explain-part desk-explain-part--${step.part} desk-explain-part--${
              step.to >= step.from ? "gain" : "loss"
            }`}
          >
            <dt>{t(`positions.explain.${step.part}`)}</dt>
            <span className="desk-explain-track" aria-hidden="true">
              <span
                className="desk-explain-bar"
                style={{ left: `${step.leftPercent}%`, width: `${step.widthPercent}%` }}
              />
            </span>
            <dd>{formatters.price.format(explain[step.part])}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

function BookExpiryCalendar({ positions, now }: Readonly<{ positions: readonly DeskPosition[]; now: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const expiries = bookExpiriesOf(positions, now);
  return (
    <section className="book-expiries" aria-label={t("positions.expiries.title")}>
      <h3 className="provider-section-title">{t("positions.expiries.title")}</h3>
      <ol className="book-expiries-list">
        {expiries.map((expiry) => {
          const isSoon =
            expiry.countdown.kind === "today" || (expiry.countdown.kind === "days" && expiry.countdown.days <= 1);
          return (
            <li key={expiry.expiryDate} className={`book-expiry${isSoon ? " book-expiry--soon" : ""}`}>
              <span className="book-expiry-date">
                {formatters.expiry.format(new Date(`${expiry.expiryDate}T00:00:00Z`))}
              </span>
              <span className="book-expiry-countdown">
                {expiry.countdown.kind === "days"
                  ? t("positions.expiries.inDays", { count: expiry.countdown.days })
                  : t("positions.expiries.today")}
              </span>
              <span>{expiry.underlyings.join(" ")}</span>
              <span>
                {t("positions.expiries.holding", {
                  count: expiry.openPositions,
                  contracts: formatters.amount.format(expiry.contracts),
                })}
              </span>
            </li>
          );
        })}
      </ol>
    </section>
  );
}

function useReferenceValuation(board: TraderBoard | null) {
  const [references, setReferences] = useState<Record<string, ValuationPoint>>({});
  const chainKey = board ? `${board.UnderlyingSymbol}|${board.ExpiryDate}` : null;
  useEffect(() => {
    if (board && chainKey && !(chainKey in references)) {
      setReferences((held) => ({ ...held, [chainKey]: valuationPointOf(board) }));
    }
  }, [board, chainKey, references]);
  const renew = () => {
    if (board && chainKey) {
      setReferences((held) => ({ ...held, [chainKey]: valuationPointOf(board) }));
    }
  };
  return { reference: chainKey ? (references[chainKey] ?? null) : null, renew };
}

export function DeskPositions({ board }: Readonly<{ board: TraderBoard | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [isShowingFlat, setIsShowingFlat] = useState(false);
  const positions = useQuery({
    queryKey: ["desk-positions"],
    queryFn: () => readFromGateway<DeskPosition[]>(deskPositionsPath()),
    refetchInterval: refreshIntervalInMilliseconds,
  });
  const amount = (value: number) => (Number.isFinite(value) ? formatters.price.format(value) : "—");
  const now = useDeskClock().now();
  const greeks = deskGreeksOf(positions.data ?? [], board);
  const hasNoPosition = (positions.data ?? []).length === 0;
  const sections = positionSectionsOf(positions.data ?? [], now);
  const { reference, renew } = useReferenceValuation(board);
  const explain =
    board && reference ? profitAndLossExplainOf(positions.data ?? [], reference, valuationPointOf(board)) : null;
  const realized = (positions.data ?? []).reduce((total, position) => total + position.realizedProfitAndLoss, 0);
  return (
    <section className="desk-positions" aria-label={t("positions.title")}>
      <header className="desk-positions-header">
        <h2 className="panel-title">{t("positions.title")}</h2>
        {(positions.data ?? []).length > 0 && (
          <p className="desk-positions-summary">
            {t("positions.summary", {
              open: sections.open.length,
              expired: sections.expired.length,
              flat: sections.flat.length,
              realized: amount(realized),
            })}
          </p>
        )}
      </header>
      <ValueAtRiskPanel />
      <DeskStressPanel />
      {positions.isError && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("positions.unavailable")}
          hint={t("positions.unavailableHint", { seconds: refreshIntervalInMilliseconds / 1_000 })}
        />
      )}
      {!positions.isError && hasNoPosition && positions.isLoading && <LoadingState label={t("positions.loading")} />}
      {!positions.isError && hasNoPosition && !positions.isLoading && (
        <EmptyState icon={<BriefcaseIcon size={18} />} title={t("positions.emptyTitle")} hint={t("positions.empty")} />
      )}
      {!positions.isError && !hasNoPosition && (
        <>
          {greeks.positionsOnTheChain > 0 && (
            <div className="desk-greeks" data-testid="desk-greeks">
              <p className="desk-greeks-caption">
                {t("positions.greeksOnTheChain", { count: greeks.positionsOnTheChain })}
              </p>
              {(
                [
                  ["delta", formatters.greek.format(greeks.delta)],
                  ["gamma", formatters.gamma.format(greeks.gamma)],
                  ["vegaPerPoint", amount(greeks.vega)],
                  ["thetaPerDay", amount(greeks.theta)],
                ] as const
              ).map(([greek, value]) => (
                <dl key={greek} className="desk-greek">
                  <dt>{t(`positions.${greek}`)}</dt>
                  <dd>{value}</dd>
                </dl>
              ))}
            </div>
          )}
          {board && greeks.positionsOnTheChain > 0 && <WhatIfPanel greeks={greeks} spot={board.SpotPrice} />}
          {board && sections.open.length > 0 && (
            <BookRiskLadder underlyingSymbol={board.UnderlyingSymbol} positions={positions.data ?? []} now={now} />
          )}
          {sections.open.length > 0 && <BookExpiryCalendar positions={positions.data ?? []} now={now} />}
          {explain && reference && explain.positionsExplained > 0 && (
            <ProfitAndLossExplainPanel explain={explain} since={reference.valuedAt} onNewReference={renew} />
          )}
          {sections.open.length > 0 && (
            <PositionsTable title={t("positions.openSection")} positions={sections.open} board={board} now={now} />
          )}
          {sections.expired.length > 0 && (
            <>
              <h3 className="provider-section-title">{t("positions.expiredSection")}</h3>
              <PositionsTable
                title={t("positions.expiredSection")}
                positions={sections.expired}
                board={board}
                now={now}
              />
            </>
          )}
          {sections.flat.length > 0 && (
            <>
              <button
                type="button"
                className="positions-flat-toggle"
                aria-expanded={isShowingFlat}
                onClick={() => setIsShowingFlat((shown) => !shown)}
              >
                {t("positions.flatSection", { count: sections.flat.length })}
              </button>
              {isShowingFlat && (
                <PositionsTable
                  title={t("positions.flatSectionTitle")}
                  positions={sections.flat}
                  board={board}
                  now={now}
                />
              )}
            </>
          )}
        </>
      )}
    </section>
  );
}
