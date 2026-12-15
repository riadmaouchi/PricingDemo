import { useQuery } from "@tanstack/react-query";
import { Fragment, useState } from "react";
import { useTranslation } from "react-i18next";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { describeExpiry } from "../chains/expiryCalendar";
import type { TraderBoard } from "../chains/traderBoard";
import { readFromGateway } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { useDeskClock } from "../shell/deskClock";
import { signedValueClassOf } from "../shell/signedValueClass";
import {
  type DeskPosition,
  deskGreeksOf,
  deskPositionsPath,
  groupedByChain,
  isExpiredPosition,
  positionSectionsOf,
  theoreticalValueOf,
  unrealizedProfitAndLossOf,
} from "./positionMarks";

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
          <TableHead className="text-right">{t("positions.theoretical")}</TableHead>
          <TableHead className="text-right">{t("positions.unrealized")}</TableHead>
          <TableHead className="text-right">{t("positions.realized")}</TableHead>
          <TableHead className="text-right">{t("positions.trades")}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {groupedByChain(positions).map((group) => {
          const unrealizedOfGroup = group.positions
            .map((position) => unrealizedProfitAndLossOf(position, theoreticalValueOf(board, position.optionId)))
            .filter(Number.isFinite)
            .reduce((total, value) => total + value, 0);
          const isMarked = group.positions.some((position) =>
            Number.isFinite(theoreticalValueOf(board, position.optionId)),
          );
          return (
            <Fragment key={`${group.underlyingSymbol}|${group.expiryDate}`}>
              <TableRow className="positions-group">
                <TableCell colSpan={4}>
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
                const theoretical = theoreticalValueOf(board, position.optionId);
                const unrealized = unrealizedProfitAndLossOf(position, theoretical);
                return (
                  <TableRow key={position.optionId} data-state={positionStateOf(position.netQuantity, isExpired)}>
                    <TableCell className="whitespace-nowrap">
                      {position.underlyingSymbol} {position.expiryDate} {formatters.strike.format(position.strike)}{" "}
                      {position.right === "Call" ? "C" : "P"}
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
                    <TableCell className="text-right">{amount(theoretical)}</TableCell>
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
  const sections = positionSectionsOf(positions.data ?? [], now);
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
      {positions.isError ? (
        <p className="quote-notice" role="alert">
          {t("positions.unavailable")}
        </p>
      ) : (positions.data ?? []).length === 0 ? (
        <p className="panel-hint">{positions.isLoading ? t("positions.loading") : t("positions.empty")}</p>
      ) : (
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
