import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf } from "@pricing/desk-kit/quotes/requestInbox";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { ClientStanding } from "./ClientStanding";
import { lastPricesGivenOn, readRequestsOfTheClient } from "./lastPricesGiven";
import { useClientTiers } from "./useClientTiers";
import "./ClientAtAGlance.css";

const historyRefreshInMilliseconds = 60_000;

export function ClientAtAGlance({
  stream,
  streams,
  now,
}: Readonly<{
  stream: QuoteStreamMessage;
  streams: readonly QuoteStreamMessage[];
  now: number;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const tiers = useClientTiers();
  const history = useQuery({
    queryKey: ["requests-of-the-client", stream.ClientId, stream.UnderlyingSymbol],
    queryFn: () => readRequestsOfTheClient(stream.ClientId, stream.UnderlyingSymbol),
    refetchInterval: historyRefreshInMilliseconds,
  });
  const given = lastPricesGivenOn(stream, history.data ?? []);
  const priceOf = (price: number | null) => (price === null ? "—" : formatters.price.format(price));
  const client = clientLabelOf(stream);
  return (
    <section className="client-at-a-glance" aria-label={t("blotter.lastPrices.client", { client })}>
      <h4 className="panel-title client-at-a-glance-name" title={stream.ClientId}>
        {client} <ClientStanding clientId={stream.ClientId} streams={streams} tiers={tiers} />
      </h4>
      {history.isError && <p className="panel-hint">{t("blotter.lastPrices.unavailable")}</p>}
      {history.isSuccess && given.length === 0 && <p className="panel-hint">{t("blotter.lastPrices.none")}</p>}
      {given.length > 0 && (
        <table>
          <caption>{t("blotter.lastPrices.title")}</caption>
          <thead>
            <tr>
              <th scope="col">{t("blotter.lastPrices.when")}</th>
              <th scope="col">{t("blotter.lastPrices.quantity")}</th>
              <th scope="col">{t("blotter.bid")}</th>
              <th scope="col">{t("blotter.ask")}</th>
              <th scope="col">{t("blotter.lastPrices.outcome")}</th>
            </tr>
          </thead>
          <tbody>
            {given.map((price) => (
              <tr key={price.requestId} data-outcome={price.outcome}>
                <th scope="row">{relativeTimeOf(price.settledAt, now, formatters.relativeTime)}</th>
                <td>{formatters.amount.format(price.quantity)}</td>
                <td>{priceOf(price.bid)}</td>
                <td>{priceOf(price.ask)}</td>
                <td>{t(`blotter.lastPrices.outcomes.${price.outcome}`)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
