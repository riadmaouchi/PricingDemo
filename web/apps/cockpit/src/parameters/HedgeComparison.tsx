import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useMutation } from "@tanstack/react-query";
import { HistoryIcon } from "lucide-react";
import { type FormEvent, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { ComparedUnderlying, ComparisonField } from "./ComparisonFields";
import {
  type ComparedHedge,
  compareHedges,
  comparisonFailureOf,
  comparisonRequestOf,
  firstDraftOf,
  type HedgeComparisonDraft,
  type HedgeComparison as HedgeComparisonReport,
} from "./hedgeComparisons";

type DraftChange = Partial<HedgeComparisonDraft>;

function ComparedHedgeRow({ hedge }: Readonly<{ hedge: ComparedHedge }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const basisPoints = (slippage: number | null) => (slippage === null ? "—" : formatters.ticks.format(slippage));
  const name = hedge.strategy.toUpperCase();
  const setting = hedge.strategy === "Pov" ? `${name} ${formatters.percent.format(hedge.participationRate)}` : name;
  if (hedge.refusal !== null) {
    return (
      <TableRow>
        <TableCell>{setting}</TableCell>
        <TableCell colSpan={5}>
          {t(`hedgeComparison.refusals.${hedge.refusal}`, { defaultValue: hedge.refusal })}
        </TableCell>
      </TableRow>
    );
  }
  return (
    <TableRow>
      <TableCell>
        {setting}
        {hedge.strategy === "Vwap" && !hedge.followsVolumeProfile && (
          <span className="comparison-note"> {t("hedgeComparison.withoutProfile")}</span>
        )}
      </TableCell>
      <TableCell>
        {formatters.units.format(hedge.filled)}
        {hedge.state === "Expired" && <span className="comparison-note"> {t("hedgeComparison.notFilled")}</span>}
      </TableCell>
      <TableCell>{hedge.averagePrice === null ? "—" : formatters.price.format(hedge.averagePrice)}</TableCell>
      <TableCell>{basisPoints(hedge.slippageAgainstArrival)}</TableCell>
      <TableCell>{basisPoints(hedge.slippageAgainstTimeWeightedPrice)}</TableCell>
      <TableCell>{basisPoints(hedge.slippageAgainstVolumeWeightedPrice)}</TableCell>
    </TableRow>
  );
}

function ComparisonReport({ report }: Readonly<{ report: HedgeComparisonReport }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const price = (value: number | null) => (value === null ? "—" : formatters.price.format(value));
  if (report.hedges.length === 0) {
    return (
      <EmptyState
        icon={<HistoryIcon size={18} />}
        title={t("hedgeComparison.notRecorded")}
        hint={t("hedgeComparison.notRecordedHint")}
      />
    );
  }
  return (
    <>
      <p className="comparison-period">
        {t("hedgeComparison.period", {
          arrival: price(report.arrivalPrice),
          timeWeighted: price(report.periodTimeWeightedPrice),
          volumeWeighted: price(report.periodVolumeWeightedPrice),
          volume: formatters.compactAmount.format(report.periodTradedVolume),
          underlying: report.underlyingSymbol,
        })}
      </p>
      <Table className="desk-table text-xs" aria-label={t("hedgeComparison.report")}>
        <TableHeader>
          <TableRow>
            {(["setting", "filled", "average", "againstArrival", "againstTwap", "againstVwap"] as const).map(
              (column) => (
                <TableHead key={column}>{t(`hedgeComparison.columns.${column}`)}</TableHead>
              ),
            )}
          </TableRow>
        </TableHeader>
        <TableBody>
          {report.hedges.map((hedge) => (
            <ComparedHedgeRow key={`${hedge.strategy}-${hedge.participationRate}`} hedge={hedge} />
          ))}
        </TableBody>
      </Table>
      <p className="comparison-note">{t("hedgeComparison.signs")}</p>
    </>
  );
}

export function HedgeComparison({ underlyingSymbols }: Readonly<{ underlyingSymbols: readonly string[] }>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const clock = useDeskClock();
  const [draft, setDraft] = useState(() => firstDraftOf(underlyingSymbols[0] ?? "", clock.now()));
  const comparison = useMutation({
    mutationFn: compareHedges,
    onError: (error) => toast.error(t(`hedgeComparison.failures.${comparisonFailureOf(error)}`)),
  });
  const change = (changed: DraftChange) => setDraft((held) => ({ ...held, ...changed }));
  const compare = (event: FormEvent) => {
    event.preventDefault();
    const request = comparisonRequestOf(draft, language, clock.now());
    if (typeof request === "string") {
      toast.error(t(`hedgeComparison.problems.${request}`));
      return;
    }
    comparison.mutate(request);
  };
  return (
    <section className="comparison" aria-label={t("hedgeComparison.title")}>
      <h3 className="provider-section-title">{t("hedgeComparison.title")}</h3>
      <p className="panel-hint">{t("hedgeComparison.hint")}</p>
      <form className="comparison-form" onSubmit={compare}>
        <ComparedUnderlying
          underlyingSymbols={underlyingSymbols}
          value={draft.underlyingSymbol}
          onChange={(underlyingSymbol) => change({ underlyingSymbol })}
        />
        <ToggleGroup
          type="single"
          value={draft.side}
          onValueChange={(side) => {
            if (side === "Buy" || side === "Sell") {
              change({ side });
            }
          }}
          aria-label={t("hedgeComparison.side")}
        >
          <ToggleGroupItem value="Buy">{t("hedgeComparison.buy")}</ToggleGroupItem>
          <ToggleGroupItem value="Sell">{t("hedgeComparison.sell")}</ToggleGroupItem>
        </ToggleGroup>
        <ComparisonField
          label={t("hedgeComparison.units")}
          value={draft.units}
          onChange={(units) => change({ units })}
        />
        <ComparisonField
          label={t("hedgeComparison.start")}
          type="datetime-local"
          value={draft.startsAt}
          onChange={(startsAt) => change({ startsAt })}
        />
        <ComparisonField
          label={t("riskStrip.hedgeDuration")}
          value={draft.durationInMinutes}
          onChange={(durationInMinutes) => change({ durationInMinutes })}
        />
        <ComparisonField
          label={t("riskStrip.hedgeLimit")}
          value={draft.limitPrice}
          onChange={(limitPrice) => change({ limitPrice })}
        />
        <ComparisonField
          label={t("hedgeComparison.firstShare")}
          value={draft.participations[0] ?? ""}
          onChange={(share) => change({ participations: [share, draft.participations[1] ?? ""] })}
        />
        <ComparisonField
          label={t("hedgeComparison.secondShare")}
          value={draft.participations[1] ?? ""}
          onChange={(share) => change({ participations: [draft.participations[0] ?? "", share] })}
        />
        <Button type="submit" size="sm" disabled={comparison.isPending}>
          {t("hedgeComparison.compare")}
        </Button>
      </form>
      {comparison.isPending && <LoadingState label={t("hedgeComparison.running")} />}
      {comparison.data && <ComparisonReport report={comparison.data} />}
    </section>
  );
}
