import type { DeskLanguage } from "../i18n/deskLanguage";
import { isStrategy, type QuoteStreamMessage } from "./quoteStreams";

export type ManualPrices = { bid: string; ask: string };

export const priceShortcuts = ["joinTheMarket", "improveByATick", "aroundTheFair"] as const;
export type PriceShortcut = (typeof priceShortcuts)[number];

const decimalsOf = (tickSize: string) => tickSize.split(".")[1]?.length ?? 0;

function ticksOf(price: number, tick: number, rounding: (value: number) => number): number {
  return rounding(Number((price / tick).toFixed(6)));
}

function typedIn(language: DeskLanguage, ticks: number, tickSize: string): string {
  const text = (ticks * Number(tickSize)).toFixed(decimalsOf(tickSize));
  return language === "fr" ? text.replace(".", ",") : text;
}

export function shortcutPricesOf(
  stream: QuoteStreamMessage,
  shortcut: PriceShortcut,
  language: DeskLanguage,
): ManualPrices | null {
  const tick = Number(stream.TickSize);
  const fair = stream.TheoreticalValue;
  if (!(tick > 0) || !Number.isFinite(fair)) {
    return null;
  }
  const highestBid = ticksOf(fair, tick, Math.floor);
  const lowestAsk = ticksOf(fair, tick, Math.ceil);
  const screenBid = stream.ScreenBid === null ? null : ticksOf(Number(stream.ScreenBid), tick, Math.round);
  const screenAsk = stream.ScreenAsk === null ? null : ticksOf(Number(stream.ScreenAsk), tick, Math.round);
  const spread = Math.max(1, stream.HalfSpreadInTicks);
  const [bid, ask] =
    shortcut === "aroundTheFair"
      ? [highestBid - spread, lowestAsk + spread]
      : shortcut === "joinTheMarket"
        ? [screenBid ?? highestBid - spread, screenAsk ?? lowestAsk + spread]
        : [(screenBid ?? highestBid - spread) + 1, (screenAsk ?? lowestAsk + spread) - 1];
  const keptBid = Math.min(bid, highestBid);
  const keptAsk = Math.max(ask, lowestAsk);
  if (!isStrategy(stream) && keptBid <= 0) {
    return { bid: "", ask: typedIn(language, keptAsk, stream.TickSize) };
  }
  return { bid: typedIn(language, keptBid, stream.TickSize), ask: typedIn(language, keptAsk, stream.TickSize) };
}
