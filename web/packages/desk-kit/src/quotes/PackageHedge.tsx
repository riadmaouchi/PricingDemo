import "./PackageHedge.css";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import type { QuoteStreamMessage } from "./quoteStreams";

export function DeltaHedgeChoice({
  hedgesDelta,
  onHedgesDelta,
}: Readonly<{ hedgesDelta: boolean; onHedgesDelta: (hedgesDelta: boolean) => void }>) {
  const { t } = useTranslation();
  const choiceId = useId();
  const hintId = useId();
  return (
    <div className="delta-hedge-choice">
      <input
        id={choiceId}
        type="checkbox"
        checked={hedgesDelta}
        aria-describedby={hintId}
        onChange={(event) => onHedgesDelta(event.target.checked)}
      />
      <label htmlFor={choiceId}>{t("quotes.deltaHedge.choice")}</label>
      <small id={hintId} className="delta-hedge-hint">
        {t("quotes.deltaHedge.hint")}
      </small>
    </div>
  );
}

export function DeltaHedgeLine({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (stream.DeltaHedge !== null) {
    return (
      <p className="delta-hedge-line">
        {t("quotes.deltaHedge.traded", {
          side: t(stream.DeltaHedge.Side === "Buy" ? "quotes.deltaHedge.sides.Buy" : "quotes.deltaHedge.sides.Sell"),
          units: formatters.units.format(Number(stream.DeltaHedge.Units)),
          underlying: stream.UnderlyingSymbol,
          price: formatters.price.format(Number(stream.DeltaHedge.Price)),
        })}
      </p>
    );
  }
  return stream.HedgesDelta && stream.TradePrice === null ? (
    <p className="delta-hedge-line">{t("quotes.deltaHedge.pending")}</p>
  ) : null;
}
