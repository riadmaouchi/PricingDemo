import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useTranslation } from "react-i18next";
import { clientCardOf } from "./clientCard";
import "./ClientStanding.css";

export function ClientStanding({
  clientId,
  streams,
  tiers,
}: Readonly<{ clientId: string; streams: readonly QuoteStreamMessage[]; tiers: ReadonlyMap<string, string> }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const tier = tiers.get(clientId);
  const hitRatio = clientCardOf(clientId, streams).hitRatio;
  return (
    <span className="blotter-client-standing">
      {tier && <span className="blotter-client-tier">{tier}</span>}
      {hitRatio !== null && (
        <span className="blotter-client-hits" title={t("blotter.clientCard.hitRatio")}>
          {t("blotter.hitRatioShort", { ratio: formatters.volatility.format(hitRatio) })}
        </span>
      )}
    </span>
  );
}
