import { useQuery } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { readFromGateway } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { useDeskClock } from "../shell/deskClock";
import {
  describeExpiry,
  type ExpiryCountdown,
  expiryCountdownOf,
  nearestTradingExpiry,
  tradingAndExpired,
} from "./expiryCalendar";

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
};

export function ExpiryStrip({
  underlyingSymbol,
  expiryDate,
  onSelect,
  onNearestExpiry = onSelect,
}: Readonly<ExpiryStripProps>) {
  const expiries = useQuery({
    queryKey: ["expiries", underlyingSymbol],
    queryFn: () => readFromGateway<string[]>(`/api/instruments/underlyings/${underlyingSymbol}/expiries`),
    staleTime: 60_000,
  });
  const now = useDeskClock().now();
  const nearestExpiry = nearestTradingExpiry(expiries.data ?? [], now);
  const { trading, expired } = tradingAndExpired(expiries.data ?? [], now);
  const isShowingAnExpiredChain = expired.includes(expiryDate);
  const { t } = useTranslation();
  const formatters = useDeskFormatters();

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
        <Popover>
          <PopoverTrigger asChild>
            <button
              type="button"
              className={`expiry-tab expiry-tab--expired h-full${isShowingAnExpiredChain ? " expiry-tab--active" : ""}`}
            >
              <span className="expiry-tab-date">
                {isShowingAnExpiredChain ? describeExpiry(expiryDate, formatters.expiry) : t("expiries.expiredTitle")}
              </span>{" "}
              <span className="expiry-tab-countdown">{t("expiries.expiredCount", { count: expired.length })}</span>
            </button>
          </PopoverTrigger>
          <PopoverContent align="start" className="w-52 p-1">
            <ul className="expired-expiries" aria-label={t("expiries.expiredTitle")}>
              {expired.map((expiry) => (
                <li key={expiry}>
                  <button
                    type="button"
                    className="expired-expiry"
                    aria-current={expiry === expiryDate}
                    onClick={() => onSelect(expiry)}
                  >
                    <span>{describeExpiry(expiry, formatters.expiry)}</span>
                    <span className="expired-expiry-label">{t("expiries.expired")}</span>
                  </button>
                </li>
              ))}
            </ul>
          </PopoverContent>
        </Popover>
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
          {trading.map((expiry) => (
            <ToggleGroupItem
              key={expiry}
              value={expiry}
              aria-label={describeExpiry(expiry, formatters.expiry)}
              className="expiry-tab h-full"
            >
              <span className="expiry-tab-date">{describeExpiry(expiry, formatters.expiry)}</span>
              <span className="expiry-tab-countdown">{countdownLabel(t, expiryCountdownOf(expiry, now))}</span>
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
      )}
    </nav>
  );
}
