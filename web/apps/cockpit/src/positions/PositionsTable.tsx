import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { signedValueClassOf } from "@pricing/desk-kit/shell/signedValueClass";
import { Fragment } from "react";
import { useTranslation } from "react-i18next";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import {
  type DeskPosition,
  groupedByChain,
  isExpiredPosition,
  positionMarksOf,
  unrealizedProfitAndLossOf,
} from "./positionMarks";

addCockpitViewMessages();

function positionStateOf(netQuantity: number, isExpired: boolean): "flat" | "expired" | "open" {
  if (netQuantity === 0) {
    return "flat";
  }
  return isExpired ? "expired" : "open";
}

const noChosenOption: readonly string[] = [];

export function PositionsTable({
  title,
  positions,
  board,
  now,
  chosenOptionIds = noChosenOption,
}: Readonly<{
  title: string;
  positions: DeskPosition[];
  board: TraderBoard | null;
  now: number;
  chosenOptionIds?: readonly string[];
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
                  <TableRow
                    key={position.optionId}
                    data-state={positionStateOf(position.netQuantity, isExpired)}
                    {...(chosenOptionIds.includes(position.optionId) ? { "aria-current": "true" as const } : {})}
                  >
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
