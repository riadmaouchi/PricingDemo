import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountOf, type DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useTranslation } from "react-i18next";
import "./DeskExposure.css";

export function DeskExposure({ desk }: Readonly<{ desk: DeskQuotingMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const dollars = (wire: string) => formatters.amount.format(Math.round(amountOf(wire)));
  return (
    <section aria-label={t("blotter.exposure")}>
      <h3 className="provider-section-title">{t("blotter.exposure")}</h3>
      {desk.Exposure.length === 0 ? (
        <p className="panel-hint">{t("blotter.noExposure")}</p>
      ) : (
        <ul className="desk-exposure-lines">
          {desk.Exposure.map((underlying) => (
            <li key={underlying.UnderlyingSymbol}>
              {t("blotter.exposureLine", {
                underlying: underlying.UnderlyingSymbol,
                delta: dollars(underlying.DollarDelta),
                vega: dollars(underlying.VegaPerVolatilityPoint),
              })}
            </li>
          ))}
        </ul>
      )}
      <p className="desk-exposure-total">{t("blotter.netVega", { vega: dollars(desk.NetVegaPerVolatilityPoint) })}</p>
    </section>
  );
}
