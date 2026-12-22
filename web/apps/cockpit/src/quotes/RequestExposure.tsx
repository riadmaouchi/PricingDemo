import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { exposuresAfterTradeOf } from "./exposureAfterTrade";
import type { LimitLevel } from "./limitUsage";
import "./RequestExposure.css";

const closeToTheLimit = 0.8;

function GreekAgainstItsLimit({ text, share, level }: Readonly<{ text: string; share: number; level: LimitLevel }>) {
  const textId = useId();
  return (
    <span className="request-exposure-greek" data-level={level}>
      <span id={textId}>{text}</span>
      <meter
        className="request-exposure-bar"
        aria-labelledby={textId}
        data-level={level}
        min={0}
        max={1}
        low={closeToTheLimit}
        high={1}
        optimum={0}
        value={Math.min(share, 1)}
      />
    </span>
  );
}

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
            <GreekAgainstItsLimit
              text={t("riskStrip.deltaAfter", {
                added: signed.format(exposure.addedDelta),
                after: dollars(exposure.deltaAfter),
              })}
              share={exposure.deltaShare}
              level={exposure.deltaLevel}
            />
            <GreekAgainstItsLimit
              text={t("riskStrip.vegaAfter", {
                added: signed.format(exposure.addedVega),
                after: dollars(exposure.vegaAfter),
              })}
              share={exposure.vegaShare}
              level={exposure.vegaLevel}
            />
          </li>
        ))}
      </ul>
    </section>
  );
}
