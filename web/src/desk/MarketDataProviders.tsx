import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { ExternalLinkIcon, RefreshCwIcon, SlidersHorizontalIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { readFromGateway, submitToGateway } from "../gateway/gatewayRequests";
import { localeOf, useDeskLanguage } from "../i18n/deskLanguage";
import { useDeskClock } from "../shell/deskClock";
import {
  type CalibrationOutcome,
  calibrationStatusOf,
  listingStatusOf,
  type OptionChainReconciliationSummary,
  type ProviderSection,
  type ProviderStatus,
  providerSections,
  providersOf,
} from "./providerCatalog";
import {
  describeVenues,
  secondsSince,
  spotStatusOf,
  useVenueHealth,
  type VenueHealthMessage,
  venueHealthUnderlying,
} from "./venueHealth";

export function describeReconciliation(t: TFunction, summary: OptionChainReconciliationSummary): string {
  const outcome = t("providers.reconciliation", {
    listed: summary.listedChains,
    revised: summary.revisedChains,
    delisted: summary.delistedListings,
  });
  return summary.unavailableVenues.length > 0
    ? `${outcome} · ${t("providers.unavailable", { venues: summary.unavailableVenues.join(", ") })}`
    : outcome;
}

export function describeCalibration(t: TFunction, outcome: CalibrationOutcome): string {
  if (outcome.isCalibrated) {
    return t("providers.calibrationOf.calibrated");
  }
  if (outcome.missingMarketData) {
    return t("providers.calibrationOf.missing", { missing: outcome.missingMarketData });
  }
  return t("providers.calibrationOf.rejected", { rejection: outcome.rejection ?? "?" });
}

type Run<TResult> = { result: TResult; at: Date } | null;

function StatusDot({ status, label }: Readonly<{ status: ProviderStatus; label: string }>) {
  return (
    <span className={`provider-status provider-status--${status}`} title={label}>
      <span className="status-dot" aria-hidden="true" />
      <span className="visually-hidden">{label}</span>
    </span>
  );
}

function VenueFreshness({
  health,
  venue,
}: Readonly<{ health: readonly VenueHealthMessage[] | undefined; venue: string }>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const line = health?.find((candidate) => candidate.Venue === venue);
  if (!line) {
    return null;
  }
  const now = clock.now();
  const spotAge = secondsSince(line.SpotQuotedAtUnixMilliseconds, now);
  const optionsAge = secondsSince(line.OptionsQuotedAtUnixMilliseconds, now);
  const staleness = line.AreOptionsFresh ? "" : ` ${t("providers.health.stale")}`;
  const options =
    optionsAge === null
      ? ""
      : ` · ${t("providers.health.options", { seconds: optionsAge, expiries: line.QuotedExpiries })}${staleness}`;
  return (
    <span className="provider-feed" data-testid={`venue-health-${venue}`}>
      {spotAge === null ? t("providers.health.noSpot") : t("providers.health.spot", { seconds: spotAge })}
      {options}
    </span>
  );
}

export function MarketDataProviders({
  readVenueHealth = describeVenues,
  sections = providerSections,
}: {
  readVenueHealth?: typeof describeVenues;
  sections?: readonly ProviderSection[];
} = {}) {
  const clock = useDeskClock();
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const queryClient = useQueryClient();
  const [lastReconciliation, setLastReconciliation] = useState<Run<OptionChainReconciliationSummary>>(null);
  const [lastCalibration, setLastCalibration] = useState<Run<CalibrationOutcome[]>>(null);
  const timeFormatter = new Intl.DateTimeFormat(localeOf(language), { timeStyle: "medium" });
  const venueHealth = useVenueHealth(venueHealthUnderlying, readVenueHealth);

  const synchronize = useMutation({
    mutationFn: () =>
      submitToGateway<OptionChainReconciliationSummary>("/api/instruments/option-chains/reconciliations", {}),
    onSuccess: (summary) => {
      setLastReconciliation({ result: summary, at: new Date(clock.now()) });
      void queryClient.invalidateQueries({ queryKey: ["expiries"] });
      toast.success(t("providers.synchronized"), { description: describeReconciliation(t, summary) });
    },
    onError: () => toast.error(t("providers.synchronizationFailed")),
  });
  const calibrate = useMutation({
    mutationFn: async () =>
      submitToGateway<CalibrationOutcome[]>("/api/pricing-parameters/underlying-pricing-parameters/calibrations", {
        underlyingSymbols: await readFromGateway<string[]>("/api/instruments/underlyings?limit=100"),
      }),
    onSuccess: (outcomes) => {
      setLastCalibration({ result: outcomes, at: new Date(clock.now()) });
      toast.success(
        t("providers.calibrated", {
          calibrated: outcomes.filter((outcome) => outcome.isCalibrated).length,
          total: outcomes.length,
        }),
      );
    },
    onError: () => toast.error(t("providers.calibrationFailed")),
  });

  const statusOf = (section: ProviderSection, providerId: string): ProviderStatus => {
    if (section === "listings") {
      return listingStatusOf(providerId, lastReconciliation?.result ?? null);
    }
    if (section === "spot") {
      return spotStatusOf(providerId, venueHealth.data);
    }
    return calibrationStatusOf(lastCalibration?.result ?? null);
  };

  const actionOf = (section: ProviderSection) => {
    if (section === "listings") {
      return (
        <Button size="sm" variant="secondary" onClick={() => synchronize.mutate()} disabled={synchronize.isPending}>
          <RefreshCwIcon className={synchronize.isPending ? "animate-spin" : ""} />
          {synchronize.isPending ? t("providers.synchronizing") : t("providers.synchronize")}
        </Button>
      );
    }
    if (section === "volatility") {
      return (
        <Button size="sm" variant="secondary" onClick={() => calibrate.mutate()} disabled={calibrate.isPending}>
          <SlidersHorizontalIcon />
          {calibrate.isPending ? t("providers.calibrating") : t("providers.calibrate")}
        </Button>
      );
    }
    return null;
  };

  const lastRunOf = (section: ProviderSection) => {
    const runs: Record<ProviderSection, typeof lastCalibration | typeof lastReconciliation | null> = {
      listings: lastReconciliation,
      spot: null,
      volatility: lastCalibration,
      rates: lastCalibration,
    };
    const run = runs[section];
    return run ? t("providers.lastRun", { time: timeFormatter.format(run.at) }) : null;
  };

  return (
    <Card size="sm" role="region" aria-label={t("providers.title")}>
      <CardHeader>
        <CardTitle className="panel-title">{t("providers.title")}</CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-3">
        {sections.map((section) => (
          <section key={section} className="provider-section" aria-label={t(`providers.sections.${section}.title`)}>
            <header className="provider-section-header">
              <div>
                <h3 className="provider-section-title">{t(`providers.sections.${section}.title`)}</h3>
                <p className="provider-section-description">{t(`providers.sections.${section}.description`)}</p>
              </div>
              {actionOf(section)}
            </header>
            <ul className="provider-list">
              {providersOf(section).map((provider) => {
                const status = statusOf(section, provider.id);
                return (
                  <li key={provider.id} className="provider-row">
                    <StatusDot status={status} label={t(`providers.status.${status}`)} />
                    <a href={provider.website} target="_blank" rel="noreferrer" className="provider-name">
                      {provider.name}
                      <ExternalLinkIcon className="size-3 opacity-50" aria-hidden="true" />
                    </a>
                    {section === "spot" && <VenueFreshness health={venueHealth.data} venue={provider.id} />}
                    {(provider.feeds ?? [])
                      .filter(() => section !== "listings" && section !== "spot")
                      .map((feed) => (
                        <span key={feed} className="provider-feed">
                          {t(`providers.feeds.${feed as "dvol" | "realizedVolatility" | "treasuryBill"}`)}
                        </span>
                      ))}
                  </li>
                );
              })}
            </ul>
            {section === "volatility" && lastCalibration && (
              <ul className="calibration-outcomes">
                {lastCalibration.result.map((outcome) => (
                  <li
                    key={outcome.underlyingSymbol}
                    className={outcome.isCalibrated ? "calibration-ok" : "calibration-missing"}
                  >
                    <span className="font-mono">{outcome.underlyingSymbol}</span> {describeCalibration(t, outcome)}
                  </li>
                ))}
              </ul>
            )}
            {lastRunOf(section) && <p className="provider-last-run">{lastRunOf(section)}</p>}
          </section>
        ))}
      </CardContent>
    </Card>
  );
}
