import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import "./LastLookPanel.css";

type LastLook = Wire.LastLookMessage;
type LastLookHit = Wire.LastLookHitMessage;

type HitReading = { outcome: string; current: string | null };

function readingOf(hit: LastLookHit, t: TFunction, price: (wire: string | null) => string): HitReading {
  if (hit.Outcome === "AcceptedAtThePriceSeen") {
    return {
      outcome: t("blotter.lastLook.acceptedAsSeen", { price: price(hit.ServedPrice), version: hit.ServedVersion }),
      current: null,
    };
  }
  if (hit.Outcome === "AcceptedAtABetterPrice") {
    return {
      outcome: t("blotter.lastLook.acceptedBetter", {
        served: price(hit.ServedPrice),
        servedVersion: hit.ServedVersion,
        improvement: price(hit.ImprovementForTheClient),
        seen: price(hit.SeenPrice),
        seenVersion: hit.SeenVersion,
      }),
      current: null,
    };
  }
  const refusal = hit.Refusal ?? "NotStreaming";
  const reason = t(`quotes.rejection.${refusal}`, { defaultValue: refusal });
  return {
    outcome: t("blotter.lastLook.refused", { reason, seen: price(hit.SeenPrice), seenVersion: hit.SeenVersion }),
    current:
      hit.ServedVersion === null
        ? null
        : t("blotter.lastLook.currentWas", { price: price(hit.ServedPrice), version: hit.ServedVersion }),
  };
}

export function LastLookPanel({ lastLook }: Readonly<{ lastLook: LastLook | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (lastLook === null) {
    return null;
  }
  const seconds = (milliseconds: number) => formatters.amount.format(milliseconds / 1_000);
  const price = (wire: string | null) => (wire === null ? "—" : formatters.price.format(Number(wire)));
  const hits = [...lastLook.Hits].sort((left, right) => right.AtUnixMilliseconds - left.AtUnixMilliseconds);
  return (
    <section className="last-look" aria-label={t("blotter.lastLook.title")}>
      <h4 className="panel-title">{t("blotter.lastLook.title")}</h4>
      <p className="last-look-rule">
        {t("blotter.lastLook.rule", {
          validity: seconds(lastLook.QuoteValidityMilliseconds),
          tolerance: seconds(lastLook.MarketDataToleranceMilliseconds),
        })}
      </p>
      {hits.length === 0 ? (
        <p className="last-look-none">{t("blotter.lastLook.noHit")}</p>
      ) : (
        <ol className="last-look-hits">
          {hits.map((hit) => {
            const reading = readingOf(hit, t, price);
            return (
              <li key={`${hit.AtUnixMilliseconds}-${hit.Side}-${hit.SeenVersion}`} data-outcome={hit.Outcome}>
                <time dateTime={new Date(hit.AtUnixMilliseconds).toISOString()}>
                  {formatters.time.format(hit.AtUnixMilliseconds)}
                </time>{" "}
                <strong>{t(hit.Side === "Sell" ? "blotter.lastLook.sell" : "blotter.lastLook.buy")}</strong>{" "}
                {reading.outcome}
                {reading.current !== null && <span className="last-look-current"> {reading.current}</span>}
              </li>
            );
          })}
        </ol>
      )}
    </section>
  );
}
