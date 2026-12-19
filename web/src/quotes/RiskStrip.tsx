import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { useDeskQuoteRequests } from "./deskQuoteRequests";
import { HaltQuoting } from "./HaltQuoting";
import { limitUsagesOf } from "./limitUsage";
import type { DeskQuotingMessage } from "./quoteStreams";
import "./RiskStrip.css";

const riskRefreshInMilliseconds = 3_000;

export function RiskStrip() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const [desk, setDesk] = useState<DeskQuotingMessage | null>(null);
  const refresh = useCallback(
    () =>
      client
        .describeDesk()
        .then(setDesk)
        .catch(() => {}),
    [client],
  );
  useEffect(() => {
    void refresh();
    const timer = window.setInterval(() => void refresh(), riskRefreshInMilliseconds);
    return () => window.clearInterval(timer);
  }, [refresh]);
  const halt = (reason: string) =>
    client
      .haltQuoting(reason)
      .then(() => refresh().then(() => true))
      .catch(() => false);
  const resume = () => {
    void client
      .resumeQuoting()
      .then(refresh)
      .catch(() => {});
  };
  if (desk === null) {
    return null;
  }
  const dollars = (amount: number) => formatters.amount.format(Math.round(amount));
  const percent = new Intl.NumberFormat(formatters.amount.resolvedOptions().locale, {
    style: "percent",
    maximumFractionDigits: 0,
  });
  return (
    <section className="risk-strip" aria-label={t("riskStrip.title")} data-halted={desk.IsHalted}>
      <output className="risk-strip-status">{desk.IsHalted ? t("riskStrip.halted") : t("riskStrip.quoting")}</output>
      {desk.Exposure.length === 0 && <span className="risk-strip-flat">{t("riskStrip.flat")}</span>}
      <ul className="risk-strip-limits">
        {limitUsagesOf(desk).map((usage) => (
          <li key={usage.underlyingSymbol ?? usage.label} className="risk-strip-limit" data-level={usage.level}>
            <span className="risk-strip-name">
              {usage.underlyingSymbol === null
                ? t("riskStrip.netVega")
                : t("riskStrip.delta", { underlying: usage.underlyingSymbol })}
            </span>
            <meter
              className="risk-strip-meter"
              min={0}
              max={1}
              low={0.8}
              high={0.99}
              optimum={0}
              value={Math.min(usage.share, 1)}
              aria-label={t("riskStrip.usage", {
                held: dollars(usage.held),
                limit: dollars(usage.limit),
                percent: percent.format(usage.share),
              })}
            />
            <span className="risk-strip-value">
              {t("riskStrip.usage", {
                held: dollars(usage.held),
                limit: dollars(usage.limit),
                percent: percent.format(usage.share),
              })}
            </span>
          </li>
        ))}
      </ul>
      <span className="risk-strip-switch">
        {desk.IsHalted ? (
          <Button type="button" size="sm" onClick={resume}>
            {t("blotter.resumeQuoting")}
          </Button>
        ) : (
          <HaltQuoting onHalt={halt} />
        )}
      </span>
    </section>
  );
}
