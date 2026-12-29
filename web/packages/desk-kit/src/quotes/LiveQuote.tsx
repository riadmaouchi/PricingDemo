import { type CSSProperties, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { ClientSideButton } from "./ClientSideButton";
import {
  allows,
  amountOf,
  type ClientSide,
  canHit,
  countdownFraction,
  isMadeAgainstAScreen,
  isSizeAdjusted,
  millisecondsLeftToHit,
  type QuoteStreamMessage,
} from "./quoteStreams";

const clientSides: ClientSide[] = ["Sell", "Buy"];

export function LiveQuote({
  stream,
  now,
  isSending,
  onHit,
  onCancel,
}: Readonly<{
  stream: QuoteStreamMessage;
  now: number;
  isSending: boolean;
  onHit: (side: ClientSide) => void;
  onCancel: () => void;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [validFor, setValidFor] = useState<{ version: number; milliseconds: number } | null>(null);
  const left = millisecondsLeftToHit(stream, now);
  useEffect(() => {
    setValidFor((held) =>
      held?.version === stream.QuoteVersion ? held : { version: stream.QuoteVersion, milliseconds: left },
    );
  }, [stream.QuoteVersion, left]);
  const fraction = countdownFraction(left, validFor?.version === stream.QuoteVersion ? validFor.milliseconds : left);
  const price = (wire: string | null) => (wire === null ? "—" : formatters.price.format(amountOf(wire)));
  const validity = () => {
    if (stream.Status !== "Streaming" || stream.QuoteVersion <= 0) {
      return t("quotes.waiting");
    }
    const version = t("quotes.version", { version: stream.QuoteVersion });
    const validFor = t("quotes.validFor", {
      seconds: formatters.amount.format(millisecondsLeftToHit(stream, now) / 1000),
    });
    return `${version} · ${validFor}`;
  };
  return (
    <>
      <div className="quote-sides">
        {clientSides.map((side) => (
          <ClientSideButton
            key={side}
            stream={stream}
            side={side}
            isDisabled={isSending || !canHit(stream, side, now)}
            onHit={onHit}
          />
        ))}
      </div>
      <p className="quote-hold-hint">{t("quotes.holdToTrade")}</p>
      {isMadeAgainstAScreen(stream) && (
        <>
          <p className="quote-context" data-testid="quote-screen">
            {t("quotes.screen", { bid: price(stream.ScreenBid), ask: price(stream.ScreenAsk) })}
          </p>
          <p className="quote-context" data-testid="quote-size">
            {isSizeAdjusted(stream)
              ? t("quotes.sizeAdjustment", { bid: stream.SizeTicksOnBid, ask: stream.SizeTicksOnAsk })
              : t("quotes.sizeCovered")}
          </p>
        </>
      )}
      <div className="quote-validity-row">
        <span
          className="quote-countdown"
          aria-hidden="true"
          style={{ "--countdown": `${fraction * 360}deg` } as CSSProperties}
        />
        <meter
          className="sr-only"
          aria-label={t("quotes.countdown")}
          min={0}
          max={100}
          value={Math.round(fraction * 100)}
        />
        <p className="quote-validity" data-testid="quote-validity">
          {validity()}
        </p>
      </div>
      {allows(stream, "Cancel") && (
        <Button type="button" variant="ghost" size="sm" onClick={onCancel}>
          {t("quotes.cancel")}
        </Button>
      )}
    </>
  );
}
