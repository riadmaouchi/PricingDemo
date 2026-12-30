import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { type DeskQuotingMessage, isOpen, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { type AmountAgainstItsLimit, clientSides, exposureAfterTradeOf } from "./exposureAfterTrade";
import "./RequestExposure.css";

const riskRefreshInMilliseconds = 5_000;

function RiskAmount({ risk }: Readonly<{ risk: AmountAgainstItsLimit | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (risk === null) {
    return <td>—</td>;
  }
  return (
    <td data-level={risk.level}>
      {formatters.compactAmount.format(risk.amount)}
      {risk.level !== "comfortable" && (
        <span className="request-exposure-share">
          {formatters.percent.format(risk.share)}
          <span className="sr-only"> {t("riskStrip.ofItsLimit")}</span>
        </span>
      )}
    </td>
  );
}

export function RequestExposure({
  stream,
  desk,
}: Readonly<{ stream: QuoteStreamMessage; desk: DeskQuotingMessage | null }>) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const isMeasured = isOpen(stream) && stream.DeskPricing !== null;
  const risk = useQuery({
    queryKey: ["trade-risk", stream.RequestId],
    queryFn: () => client.describeTradeRisk(stream.RequestId),
    enabled: isMeasured,
    refetchInterval: riskRefreshInMilliseconds,
  });
  const measured = risk.isError ? null : (risk.data ?? null);
  const exposure = desk === null || !isMeasured ? null : exposureAfterTradeOf(stream, desk, measured);
  if (exposure === null) {
    return null;
  }
  const { lines, change, refusal, isEstimated } = exposure;
  const refusedSides = clientSides.filter((side) => refusal[side] !== null);
  return (
    <section className="request-exposure" aria-label={t("riskStrip.ifTraded")}>
      <table>
        <caption className="panel-title">{t("riskStrip.ifTraded")}</caption>
        <thead>
          <tr>
            <th scope="col">
              <span className="sr-only">{t("riskStrip.measure")}</span>
            </th>
            <th scope="col">{t("riskStrip.now")}</th>
            {clientSides.map((side) => (
              <th key={side} scope="col">
                {t(`riskStrip.ifClient.${side}`)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {lines.map((line) => (
            <tr key={line.measure}>
              <th scope="row">{t(`riskStrip.measures.${line.measure}`)}</th>
              <RiskAmount risk={line.now} />
              {clientSides.map((side) => (
                <RiskAmount key={side} risk={line.after[side]} />
              ))}
            </tr>
          ))}
          <tr className="request-exposure-change">
            <th scope="row" colSpan={2}>
              {t("riskStrip.riskOfTheBook")}
            </th>
            {clientSides.map((side) => (
              <td key={side} data-change={change?.[side]}>
                {change === null ? "—" : t(`riskStrip.bookChange.${change[side]}`)}
              </td>
            ))}
          </tr>
        </tbody>
      </table>
      {refusedSides.map((side) => (
        <p key={side} className="request-exposure-refusal">
          {t(`riskStrip.refusedIfClient.${side}`, { reason: t(`quotes.rejection.${refusal[side]}`) })}
        </p>
      ))}
      <p className="panel-hint">{t("riskStrip.howToReadTheBook")}</p>
      {isEstimated && <p className="panel-hint">{t("riskStrip.estimatedRisk")}</p>}
    </section>
  );
}
