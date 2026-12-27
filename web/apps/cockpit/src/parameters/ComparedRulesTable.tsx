import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import type { ComparedQuotingRules } from "./quotingRulesComparisons";

const followedHorizonInMilliseconds = 60_000;

const columns = ["setting", "trades", "hitRatio", "edge", "markOut", "refused", "partial", "peakDelta"] as const;

export type ComparedSpread = { spreadChange: number; compared: ComparedQuotingRules };

export function SpreadChangeName({ spreadChange }: Readonly<{ spreadChange: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return spreadChange === 0
    ? t("quotingRulesComparison.inForce")
    : t("quotingRulesComparison.spreadChange", { change: formatters.ticks.format(spreadChange) });
}

function ComparedRulesRow({ spreadChange, compared }: Readonly<ComparedSpread>) {
  const formatters = useDeskFormatters();
  const markOut = compared.markOuts.find((line) => line.horizonInMilliseconds === followedHorizonInMilliseconds);
  return (
    <TableRow>
      <TableCell>
        <SpreadChangeName spreadChange={spreadChange} />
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

export function ComparedRulesTable({
  label,
  spreads,
}: Readonly<{ label: string; spreads: readonly ComparedSpread[] }>) {
  const { t } = useTranslation();
  return (
    <Table className="desk-table text-xs" aria-label={label}>
      <TableHeader>
        <TableRow>
          {columns.map((column) => (
            <TableHead key={column}>{t(`quotingRulesComparison.columns.${column}`)}</TableHead>
          ))}
        </TableRow>
      </TableHeader>
      <TableBody>
        {spreads.map((spread) => (
          <ComparedRulesRow key={spread.spreadChange} {...spread} />
        ))}
      </TableBody>
    </Table>
  );
}
