import "./LegQuotes.css";
import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { amountToWire, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { describeLegs } from "@pricing/desk-kit/quotes/strategies";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import type { LegQuoteMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

type TypedLeg = { bid: string; ask: string };

export function legQuotesToWire(
  stream: QuoteStreamMessage,
  typed: Readonly<Record<string, TypedLeg>>,
  toWire: (text: string) => string | null,
): LegQuoteMessage[] | null {
  const legs = stream.Legs.map((leg) => {
    const bid = toWire(typed[leg.OptionId]?.bid ?? "");
    const ask = toWire(typed[leg.OptionId]?.ask ?? "");
    return bid !== null && ask !== null && Number(bid) > 0 && Number(bid) < Number(ask)
      ? { OptionId: leg.OptionId, Bid: bid, Ask: ask }
      : null;
  });
  return legs.every((leg) => leg !== null) ? legs : null;
}

export function LegQuotes({
  stream,
  onFailure,
}: Readonly<{ stream: QuoteStreamMessage; onFailure: (reason: string) => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const client = useDeskQuoteRequests();
  const [typed, setTyped] = useState<Record<string, TypedLeg>>(() =>
    Object.fromEntries(
      (stream.ManualLegQuotes ?? []).map((quote) => [quote.OptionId, { bid: quote.Bid, ask: quote.Ask }]),
    ),
  );
  const legs = legQuotesToWire(stream, typed, (text) => amountToWire(text, language));
  const type = (optionId: string, side: keyof TypedLeg, text: string) =>
    setTyped((current) => ({ ...current, [optionId]: { bid: "", ask: "", ...current[optionId], [side]: text } }));
  return (
    <form
      className="leg-quotes"
      aria-label={t("blotter.byLeg.title")}
      onSubmit={(event) => {
        event.preventDefault();
        if (legs) {
          client.priceByLeg(stream.RequestId, legs).catch((error: unknown) => onFailure(reasonOf(error)));
        }
      }}
    >
      <h4 className="provider-section-title">{t("blotter.byLeg.title")}</h4>
      {stream.Legs.map((leg) => {
        const name = describeLegs(
          [
            {
              direction: leg.Direction,
              ratio: leg.Ratio,
              strike: leg.Strike,
              right: leg.Right,
              expiryDate: leg.ExpiryDate,
            },
          ],
          (strike) => formatters.strike.format(strike),
        );
        return (
          <div key={leg.OptionId} className="leg-quotes-row">
            <span className="leg-quotes-name">{name}</span>
            <Input
              aria-label={t("blotter.byLeg.bid", { leg: name })}
              inputMode="decimal"
              value={typed[leg.OptionId]?.bid ?? ""}
              onChange={(event) => type(leg.OptionId, "bid", event.target.value)}
              className="font-mono"
            />
            <Input
              aria-label={t("blotter.byLeg.ask", { leg: name })}
              inputMode="decimal"
              value={typed[leg.OptionId]?.ask ?? ""}
              onChange={(event) => type(leg.OptionId, "ask", event.target.value)}
              className="font-mono"
            />
          </div>
        );
      })}
      <p className="panel-hint">{t("blotter.byLeg.hint")}</p>
      <Button type="submit" size="sm" variant="outline" disabled={legs === null}>
        {t("blotter.byLeg.apply")}
      </Button>
    </form>
  );
}
