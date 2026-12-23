import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountOf, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { type PointerEvent, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  type HandlePrices,
  type HandleSide,
  handleMovedBy,
  handlePriceWithin,
  isSameHandlePrices,
  priceAtPosition,
  priceToWire,
  stepsOfKey,
} from "./priceHandles";
import { type PriceMark, priceScaleOf, type ScaleRange, scaleRangeOf } from "./scaleOfPrices";
import { usePendingTarget } from "./usePendingTarget";
import "./PriceScale.css";

const priceOrNone = (text: string | null) => (text === null ? null : amountOf(text));

const sideOfMark: Partial<Record<PriceMark, HandleSide>> = { myBid: "bid", myAsk: "ask" };

type Drag = { side: HandleSide; price: number; range: ScaleRange; left: number; width: number };

type PriceScaleProps = {
  stream: QuoteStreamMessage;
  onPriceManually?: ((bid: string | null, ask: string | null) => Promise<void>) | undefined;
  onFailure?: ((reason: string) => void) | undefined;
};

export function PriceScale({ stream, onPriceManually, onFailure }: Readonly<PriceScaleProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const tick = amountOf(stream.TickSize);
  const confirmed = useMemo(
    () => ({ bid: priceOrNone(stream.Bid), ask: priceOrNone(stream.Ask) }),
    [stream.Bid, stream.Ask],
  );
  const handles = usePendingTarget<HandlePrices>(confirmed, isSameHandlePrices);
  const [drag, setDrag] = useState<Drag | null>(null);
  const shown = drag === null ? handles.shown : { ...handles.shown, [drag.side]: drag.price };
  const marks = priceScaleOf({
    fair: stream.TheoreticalValue,
    tick,
    screenBid: priceOrNone(stream.ScreenBid),
    screenAsk: priceOrNone(stream.ScreenAsk),
    myBid: shown.bid,
    myAsk: shown.ask,
  });
  if (marks.length < 2) {
    return null;
  }
  const range = scaleRangeOf(marks.map((mark) => mark.ticksFromFair));
  const highestPrice = stream.TheoreticalValue + (range.lowestTicks + range.spanInTicks) * tick;
  const send = (target: HandlePrices) => {
    if (!onPriceManually || isSameHandlePrices(target, handles.shown)) {
      return;
    }
    handles
      .aimAt(target, onPriceManually(priceToWire(target.bid, tick), priceToWire(target.ask, tick)))
      .catch((error: unknown) => onFailure?.(reasonOf(error)));
  };
  const priceText = (price: number, ticksFromFair: number) =>
    `${formatters.price.format(price)} · ${t("blotter.priceScale.ticks", { ticks: formatters.ticks.format(ticksFromFair) })}`;
  const startDragging = (side: HandleSide, event: PointerEvent<HTMLElement>) => {
    const axis = event.currentTarget.parentElement?.getBoundingClientRect();
    const price = handles.shown[side];
    if (!axis || price === null) {
      return;
    }
    event.currentTarget.setPointerCapture?.(event.pointerId);
    setDrag({ side, price, range, left: axis.left, width: axis.width });
  };
  const dragTo = (event: PointerEvent<HTMLElement>) => {
    if (drag === null || drag.width <= 0) {
      return;
    }
    const pointed = priceAtPosition(
      (event.clientX - drag.left) / drag.width,
      stream.TheoreticalValue,
      tick,
      drag.range,
    );
    setDrag({ ...drag, price: handlePriceWithin(drag.side, pointed, tick, handles.shown) });
  };
  const release = () => {
    if (drag !== null) {
      send({ ...handles.shown, [drag.side]: drag.price });
      setDrag(null);
    }
  };
  return (
    <figure className="price-scale" aria-label={t("blotter.priceScale.title")}>
      <div className="price-scale-axis">
        {marks.map((mark) => {
          const side = sideOfMark[mark.mark];
          if (side === undefined || onPriceManually === undefined) {
            return (
              <span
                key={mark.mark}
                aria-hidden="true"
                className={`price-scale-mark price-scale-mark--${mark.mark}`}
                style={{ left: `${mark.percent}%` }}
              />
            );
          }
          const other = side === "bid" ? shown.ask : shown.bid;
          return (
            <span
              key={mark.mark}
              role="slider"
              tabIndex={0}
              aria-label={t(`blotter.priceScale.${mark.mark}`)}
              aria-orientation="horizontal"
              aria-valuenow={mark.price}
              aria-valuemin={side === "ask" && other !== null ? other + tick : tick}
              aria-valuemax={side === "bid" && other !== null ? other - tick : highestPrice}
              aria-valuetext={priceText(mark.price, mark.ticksFromFair)}
              data-pending={handles.isPending || drag?.side === side}
              className={`price-scale-mark price-scale-handle price-scale-mark--${mark.mark}`}
              style={{ left: `${mark.percent}%` }}
              onKeyDown={(event) => {
                const steps = stepsOfKey(event.key, event.shiftKey);
                if (steps !== 0) {
                  event.preventDefault();
                  send(handleMovedBy(side, steps, tick, handles.shown));
                }
              }}
              onPointerDown={(event) => startDragging(side, event)}
              onPointerMove={dragTo}
              onPointerUp={release}
              onPointerCancel={() => setDrag(null)}
            />
          );
        })}
      </div>
      <ol className="price-scale-legend">
        {marks.map((mark) => (
          <li key={mark.mark} className={`price-scale-item price-scale-item--${mark.mark}`}>
            <span>{t(`blotter.priceScale.${mark.mark}`)}</span>{" "}
            <span className="price-scale-price">{formatters.price.format(mark.price)}</span>{" "}
            <span className="price-scale-ticks">
              {t("blotter.priceScale.ticks", { ticks: formatters.ticks.format(mark.ticksFromFair) })}
            </span>
          </li>
        ))}
      </ol>
    </figure>
  );
}
