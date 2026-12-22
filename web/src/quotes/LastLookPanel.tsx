import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import type * as Wire from "../wire/deskWire.generated";
import "./LastLookPanel.css";

type LastLook = Wire.LastLookMessage;
type LastLookHit = Wire.LastLookHitMessage;

function HitOutcome({ hit }: Readonly<{ hit: LastLookHit }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const price = (wire: string | null) => (wire === null ? "—" : formatters.price.format(Number(wire)));
  if (hit.Outcome === "AcceptedAtThePriceSeen") {
    return <>{t("blotter.lastLook.acceptedAsSeen", { price: price(hit.ServedPrice), version: hit.ServedVersion })}</>;
  }
  if (hit.Outcome === "AcceptedAtABetterPrice") {
    return (
      <>
        {t("blotter.lastLook.acceptedBetter", {
          served: price(hit.ServedPrice),
          servedVersion: hit.ServedVersion,
          improvement: price(hit.ImprovementForTheClient),
          seen: price(hit.SeenPrice),
          seenVersion: hit.SeenVersion,
        })}
      </>
    );
  }
  const refusal = hit.Refusal ?? "NotStreaming";
  const reason = t(`quotes.rejection.${refusal}`, { defaultValue: refusal });
  return (
    <>
      {t("blotter.lastLook.refused", { reason, seen: price(hit.SeenPrice), seenVersion: hit.SeenVersion })}
      {hit.ServedVersion !== null && (
        <span className="last-look-current">
          {" "}
          {t("blotter.lastLook.currentWas", { price: price(hit.ServedPrice), version: hit.ServedVersion })}
        </span>
      )}
    </>
  );
}

export function LastLookPanel({ lastLook }: Readonly<{ lastLook: LastLook | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (lastLook === null) {
    return null;
  }
  const seconds = (milliseconds: number) => formatters.amount.format(milliseconds / 1_000);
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
          {hits.map((hit) => (
            <li key={`${hit.AtUnixMilliseconds}-${hit.Side}-${hit.SeenVersion}`} data-outcome={hit.Outcome}>
              <time dateTime={new Date(hit.AtUnixMilliseconds).toISOString()}>
                {formatters.time.format(hit.AtUnixMilliseconds)}
              </time>{" "}
              <strong>{t(hit.Side === "Sell" ? "blotter.lastLook.sell" : "blotter.lastLook.buy")}</strong>{" "}
              <HitOutcome hit={hit} />
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
