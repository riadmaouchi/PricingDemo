import { ExternalLinkIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Table, TableBody, TableCell, TableFooter, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { providersOf } from "./providerCatalog";
import {
  compositeSpotOf,
  type VenueOptionQuotesState,
  type VenueSpotState,
  venueOptionQuotesLinesOf,
  venueSpotLinesOf,
} from "./spotIndex";
import type { VenueHealthMessage } from "./venueHealth";

type MarketTableProps = { health: readonly VenueHealthMessage[]; now: number };

const spotStateTone: Record<VenueSpotState, string> = { contributes: "positive", stale: "warning", silent: "muted" };
const optionsStateTone: Record<VenueOptionQuotesState, string> = { fresh: "positive", stale: "warning", none: "muted" };

function StateBadge({ tone, label }: Readonly<{ tone: string; label: string }>) {
  return (
    <span className={`state-badge state-badge--${tone}`}>
      <span className="status-dot" aria-hidden="true" />
      {label}
    </span>
  );
}

export function SpotIndexTable({ health, now }: Readonly<MarketTableProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const composite = compositeSpotOf(health);
  const basisPoints = new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
    maximumFractionDigits: 1,
    signDisplay: "exceptZero",
  });
  return (
    <Table className="desk-table market-table" aria-label={t("markets.spotIndex")}>
      <TableHeader>
        <TableRow>
          <TableHead>{t("markets.venue")}</TableHead>
          <TableHead className="text-right">{t("markets.spot")}</TableHead>
          <TableHead className="text-right">{t("markets.gap")}</TableHead>
          <TableHead className="text-right">{t("markets.age")}</TableHead>
          <TableHead>{t("markets.status")}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {venueSpotLinesOf(providersOf("spot"), health, now).map((line) => (
          <TableRow key={line.venue} data-state={line.state}>
            <TableCell>
              <a href={line.website} target="_blank" rel="noreferrer" className="provider-name">
                {line.name}
                <ExternalLinkIcon className="size-3 opacity-50" aria-hidden="true" />
              </a>
            </TableCell>
            <TableCell className="text-right">
              {line.spotPrice === null ? "—" : formatters.price.format(line.spotPrice)}
            </TableCell>
            <TableCell
              className={`text-right ${line.gapInBasisPoints !== null && line.gapInBasisPoints > 0 ? "pnl-gain" : line.gapInBasisPoints !== null && line.gapInBasisPoints < 0 ? "pnl-loss" : ""}`}
            >
              {line.gapInBasisPoints === null
                ? "—"
                : t("markets.basisPoints", { value: basisPoints.format(line.gapInBasisPoints) })}
            </TableCell>
            <TableCell className="text-right">
              {line.ageInSeconds === null ? "—" : t("markets.seconds", { seconds: line.ageInSeconds })}
            </TableCell>
            <TableCell>
              <StateBadge tone={spotStateTone[line.state]} label={t(`markets.spotState.${line.state}`)} />
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
      <TableFooter>
        <TableRow>
          <TableCell>{t("markets.composite")}</TableCell>
          <TableCell className="text-right">{composite ? formatters.price.format(composite.price) : "—"}</TableCell>
          <TableCell colSpan={3} className="text-muted-foreground">
            {composite ? t("markets.contributors", { count: composite.contributors }) : t("markets.noComposite")}
          </TableCell>
        </TableRow>
      </TableFooter>
    </Table>
  );
}

export function OptionQuotesTable({ health, now }: Readonly<MarketTableProps>) {
  const { t } = useTranslation();
  return (
    <Table className="desk-table market-table" aria-label={t("markets.optionQuotes")}>
      <TableHeader>
        <TableRow>
          <TableHead>{t("markets.venue")}</TableHead>
          <TableHead className="text-right">{t("markets.quotedExpiries")}</TableHead>
          <TableHead className="text-right">{t("markets.age")}</TableHead>
          <TableHead>{t("markets.status")}</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {venueOptionQuotesLinesOf(providersOf("listings"), health, now).map((line) => (
          <TableRow key={line.venue} data-state={line.state}>
            <TableCell>{line.name}</TableCell>
            <TableCell className="text-right">{line.quotedExpiries}</TableCell>
            <TableCell className="text-right">
              {line.ageInSeconds === null ? "—" : t("markets.seconds", { seconds: line.ageInSeconds })}
            </TableCell>
            <TableCell>
              <StateBadge tone={optionsStateTone[line.state]} label={t(`markets.optionsState.${line.state}`)} />
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  );
}
