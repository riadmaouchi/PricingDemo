import { useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { manualPriceToWire, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { KeyHint } from "./KeyHint";
import { priceShortcuts, shortcutPricesOf } from "./priceShortcuts";

export function ManualQuote({
  stream,
  onFailure,
}: Readonly<{ stream: QuoteStreamMessage; onFailure: (reason: string) => void }>) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const { language } = useDeskLanguage();
  const [bid, setBid] = useState("");
  const [ask, setAsk] = useState("");
  const bidWire = bid.trim() === "" ? null : manualPriceToWire(stream, bid, language);
  const askWire = ask.trim() === "" ? null : manualPriceToWire(stream, ask, language);
  const isValid =
    (bid.trim() === "" || bidWire !== null) &&
    (ask.trim() === "" || askWire !== null) &&
    (bidWire !== null || askWire !== null);
  return (
    <form
      className="manual-quote"
      onSubmit={(event) => {
        event.preventDefault();
        client.priceManually(stream.RequestId, bidWire, askWire).catch((error: unknown) => onFailure(reasonOf(error)));
      }}
    >
      <Input
        data-blotter-key="price"
        aria-keyshortcuts="P"
        aria-label={t("blotter.manualBid")}
        placeholder={t("blotter.bid")}
        inputMode="decimal"
        value={bid}
        onChange={(event) => setBid(event.target.value)}
        className="font-mono"
      />
      <Input
        aria-label={t("blotter.manualAsk")}
        placeholder={t("blotter.ask")}
        inputMode="decimal"
        value={ask}
        onChange={(event) => setAsk(event.target.value)}
        className="font-mono"
      />
      <Button type="submit" size="sm" variant="outline" disabled={!isValid}>
        {t("blotter.applyManual")} <KeyHint keys="P" />
      </Button>
      <fieldset className="price-shortcuts" aria-label={t("blotter.shortcuts.label")}>
        {priceShortcuts.map((shortcut) => {
          const prices = shortcutPricesOf(stream, shortcut, language);
          return (
            <Button
              key={shortcut}
              type="button"
              size="sm"
              variant="ghost"
              disabled={prices === null}
              onClick={() => {
                if (prices) {
                  setBid(prices.bid);
                  setAsk(prices.ask);
                }
              }}
            >
              {t(`blotter.shortcuts.${shortcut}`, { ticks: Math.max(1, stream.HalfSpreadInTicks) })}
            </Button>
          );
        })}
      </fieldset>
    </form>
  );
}

export function Stepper({
  label,
  value,
  decrease,
  increase,
  keys,
}: Readonly<{
  label: string;
  keys?: string;
  value: string;
  decrease: { label: string; icon: React.ReactNode; onClick: () => void };
  increase: { label: string; icon: React.ReactNode; onClick: () => void };
}>) {
  return (
    <fieldset className="request-stepper" aria-label={label}>
      <span className="request-stepper-label">
        {label} {keys && <KeyHint keys={keys} />}
      </span>
      <Button size="icon-sm" variant="outline" aria-label={decrease.label} onClick={decrease.onClick}>
        {decrease.icon}
      </Button>
      <span className="request-stepper-value">{value}</span>
      <Button size="icon-sm" variant="outline" aria-label={increase.label} onClick={increase.onClick}>
        {increase.icon}
      </Button>
    </fieldset>
  );
}
