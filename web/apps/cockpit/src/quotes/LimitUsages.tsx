import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { type LimitUsage, limitKeyOf, limitNamesOf, limitUsagesOf } from "./limitUsage";
import "./LimitUsages.css";

addCockpitViewMessages();

export function LimitUsages({ desk, isShort = false }: Readonly<{ desk: DeskQuotingMessage; isShort?: boolean }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const dollars = (amount: number) => formatters.compactAmount.format(Math.round(amount));
  const told = (usage: LimitUsage) =>
    t("riskStrip.usage", {
      held: dollars(usage.held),
      limit: dollars(usage.limit),
      percent: formatters.percent.format(usage.share),
    });
  return (
    <ul className="risk-strip-limits">
      {limitUsagesOf(desk).map((usage) => (
        <li key={limitKeyOf(usage)} className="risk-strip-limit" data-level={usage.level} title={told(usage)}>
          <span data-testid="risk-strip-name">
            {t(`riskStrip.${usage.label}`, limitNamesOf(usage, formatters.expiry))}
          </span>
          <meter
            className="risk-strip-meter"
            min={0}
            max={1}
            low={0.8}
            high={0.99}
            optimum={0}
            value={Math.min(usage.share, 1)}
            aria-label={told(usage)}
          />
          <data className="risk-strip-value" value={Math.round(usage.held)}>
            {isShort ? formatters.percent.format(usage.share) : told(usage)}
          </data>
        </li>
      ))}
    </ul>
  );
}
