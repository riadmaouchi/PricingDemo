import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { exposuresAfterTradeOf } from "./exposureAfterTrade";
import type { DeskQuotingMessage, QuoteStreamMessage } from "./quoteStreams";
import "./RequestExposure.css";

export function RequestExposure({
  stream,
  desk,
}: Readonly<{ stream: QuoteStreamMessage; desk: DeskQuotingMessage | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const exposures = desk === null ? null : exposuresAfterTradeOf(stream, desk);
  if (exposures === null) {
    return null;
  }
  const signed = new Intl.NumberFormat(formatters.amount.resolvedOptions().locale, {
    maximumFractionDigits: 0,
    signDisplay: "exceptZero",
  });
  const dollars = (amount: number) => formatters.amount.format(Math.round(amount));
  return (
    <section className="request-exposure" aria-label={t("riskStrip.ifTraded")}>
      <h4 className="provider-section-title">{t("riskStrip.ifTraded")}</h4>
      <ul className="request-exposure-sides">
        {exposures.map((exposure) => (
          <li key={exposure.side}>
            <span className="request-exposure-side">
              {exposure.side === "Buy" ? t("riskStrip.ifBuys") : t("riskStrip.ifSells")}
            </span>
            <span className="request-exposure-greek" data-level={exposure.deltaLevel}>
              {t("riskStrip.deltaAfter", {
                added: signed.format(exposure.addedDelta),
                after: dollars(exposure.deltaAfter),
              })}
            </span>
            <span className="request-exposure-greek" data-level={exposure.vegaLevel}>
              {t("riskStrip.vegaAfter", {
                added: signed.format(exposure.addedVega),
                after: dollars(exposure.vegaAfter),
              })}
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}
