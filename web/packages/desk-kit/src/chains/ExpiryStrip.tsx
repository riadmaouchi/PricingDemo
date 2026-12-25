import { useQuery } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { lazy, Suspense, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { readFromGateway } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { useDeskClock } from "../shell/deskClock";
import "./ExpiryStrip.css";
import { ExpiredExpiriesTrigger } from "./ExpiredExpiriesTrigger";
import {
  describeExpiry,
  type ExpiryCountdown,
  expiryCountdownOf,
  nearestTradingExpiry,
  tradingAndExpired,
} from "./expiryCalendar";

const ExpiredExpiries = lazy(() => import("./ExpiredExpiries").then((module) => ({ default: module.ExpiredExpiries })));

export function countdownLabel(t: TFunction, countdown: ExpiryCountdown): string {
  if (countdown.kind === "expired") {
    return t("expiries.expired");
  }
  return countdown.kind === "today" ? t("expiries.today") : t("expiries.daysLeft", { days: countdown.days });
}

type ExpiryStripProps = {
  underlyingSymbol: string;
  expiryDate: string;
  onSelect: (expiryDate: string) => void;
  onNearestExpiry?: (expiryDate: string) => void;
  noteOf?: (expiryDate: string, tradingExpiries: readonly string[]) => string | undefined;
};

export function ExpiryStrip({
  underlyingSymbol,
  expiryDate,
  onSelect,
  onNearestExpiry = onSelect,
  noteOf,
}: Readonly<ExpiryStripProps>) {
  const expiries = useQuery({
    queryKey: ["expiries", underlyingSymbol],
    queryFn: () => readFromGateway<string[]>(`/api/instruments/underlyings/${underlyingSymbol}/expiries`),
    staleTime: 60_000,
  });
  const now = useDeskClock().now();
  const nearestExpiry = nearestTradingExpiry(underlyingSymbol, expiries.data ?? [], now);
  const { trading, expired } = tradingAndExpired(underlyingSymbol, expiries.data ?? [], now);
  const isShowingAnExpiredChain = expired.includes(expiryDate);
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const expiredLabel = isShowingAnExpiredChain
    ? describeExpiry(expiryDate, formatters.expiry)
    : t("expiries.expiredTitle");

  useEffect(() => {
    if (nearestExpiry && !expiryDate) {
      onNearestExpiry(nearestExpiry);
    }
  }, [nearestExpiry, expiryDate, onNearestExpiry]);

  return (
    <nav className="expiry-strip" aria-label={t("expiries.label")}>
      {expiries.isLoading && <span className="expiry-strip-hint">{t("expiries.loading")}</span>}
      {expiries.isError && (
        <span className="expiry-strip-hint expiry-strip-hint--alert">{t("expiries.unavailable")}</span>
      )}
      {expiries.data?.length === 0 && <span className="expiry-strip-hint">{t("expiries.none")}</span>}
      {expired.length > 0 && (
        <Suspense
          fallback={
            <ExpiredExpiriesTrigger
              label={expiredLabel}
              isActive={isShowingAnExpiredChain}
              count={expired.length}
              disabled
            />
          }
        >
          <ExpiredExpiries
            expired={expired}
            expiryDate={expiryDate}
            isShowingAnExpiredChain={isShowingAnExpiredChain}
            onSelect={onSelect}
          />
        </Suspense>
      )}
      {trading.length > 0 && (
        <ToggleGroup
          type="single"
          value={isShowingAnExpiredChain ? "" : expiryDate}
          onValueChange={(value) => {
            if (value) {
              onSelect(value);
            }
          }}
          aria-label={t("expiries.group")}
          className="h-full gap-0.5"
        >
          {trading.map((expiry) => {
            const label = describeExpiry(expiry, formatters.expiry);
            const note = noteOf?.(expiry, trading);
            return (
              <ToggleGroupItem
                key={expiry}
                value={expiry}
                aria-label={label}
                className="expiry-tab h-full"
                title={note}
              >
                <span className="expiry-tab-date">
                  {label}
                  {note && <span className="expiry-tab-event" aria-hidden="true" />}
                </span>
                <span className="expiry-tab-countdown">
                  {countdownLabel(t, expiryCountdownOf(underlyingSymbol, expiry, now))}
                </span>
              </ToggleGroupItem>
            );
          })}
        </ToggleGroup>
      )}
    </nav>
  );
}
