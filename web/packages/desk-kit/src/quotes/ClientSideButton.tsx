import { type CSSProperties, type PointerEvent, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { amountOf, type ClientSide, clientPriceOf, type QuoteStreamMessage } from "./quoteStreams";
import { usePriceFlash } from "./usePriceFlash";

export const holdToTradeInMilliseconds = 500;

function isWithin(area: DOMRect, { clientX, clientY }: PointerEvent): boolean {
  return clientX >= area.left && clientX <= area.right && clientY >= area.top && clientY <= area.bottom;
}

export function ClientSideButton({
  stream,
  side,
  isDisabled,
  onHit,
}: Readonly<{
  stream: QuoteStreamMessage;
  side: ClientSide;
  isDisabled: boolean;
  onHit: (side: ClientSide) => void;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const sidePrice = clientPriceOf(stream, side);
  const flash = usePriceFlash(amountOf(sidePrice));
  const flashClass = flash ? ` quote-side--flash-${flash}` : "";
  const priceLabelKey = side === "Buy" ? "quotes.buy" : "quotes.sell";
  const holdTimer = useRef<number | null>(null);
  const pressedArea = useRef<DOMRect | null>(null);
  const [isHolding, setIsHolding] = useState(false);
  const release = () => {
    if (holdTimer.current !== null) {
      window.clearTimeout(holdTimer.current);
      holdTimer.current = null;
    }
    setIsHolding(false);
  };
  const releaseOncePointedAway = (event: PointerEvent) => {
    if (pressedArea.current !== null && !isWithin(pressedArea.current, event)) {
      release();
    }
  };
  useEffect(
    () => () => {
      if (holdTimer.current !== null) {
        window.clearTimeout(holdTimer.current);
      }
    },
    [],
  );
  return (
    <Button
      type="button"
      className={`quote-side quote-side--${side.toLowerCase()}${flashClass}`}
      data-flash={flash ?? undefined}
      data-holding={isHolding || undefined}
      style={{ "--hold-duration": `${holdToTradeInMilliseconds}ms` } as CSSProperties}
      aria-label={
        sidePrice === null
          ? t("quotes.noPrice")
          : t(priceLabelKey, { price: formatters.price.format(amountOf(sidePrice)) })
      }
      disabled={isDisabled}
      onPointerDown={(event) => {
        if (isDisabled || event.button !== 0) {
          return;
        }
        release();
        event.currentTarget.setPointerCapture?.(event.pointerId);
        pressedArea.current = event.currentTarget.getBoundingClientRect();
        setIsHolding(true);
        holdTimer.current = window.setTimeout(() => {
          holdTimer.current = null;
          setIsHolding(false);
          onHit(side);
        }, holdToTradeInMilliseconds);
      }}
      onPointerUp={release}
      onPointerMove={releaseOncePointedAway}
      onPointerLeave={releaseOncePointedAway}
      onPointerCancel={release}
      onClick={(event) => {
        if (event.detail === 0) {
          onHit(side);
        }
      }}
    >
      <span className="quote-side-label">{t(side === "Buy" ? "quotes.buyLabel" : "quotes.sellLabel")}</span>
      <span className="quote-side-price">
        {sidePrice === null ? t("quotes.noPrice") : formatters.price.format(amountOf(sidePrice))}
      </span>
    </Button>
  );
}
