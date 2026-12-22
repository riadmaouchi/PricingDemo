import type { ClientSide } from "./quoteStreams";

export type SeenPrice = { requestId: string; side: ClientSide; price: number };

export function priceImprovementOf(
  seen: SeenPrice | null,
  requestId: string,
  tradedSide: ClientSide,
  tradedPrice: number,
) {
  if (seen === null || seen.requestId !== requestId || seen.side !== tradedSide || !Number.isFinite(seen.price)) {
    return null;
  }
  return tradedSide === "Buy" ? seen.price - tradedPrice : tradedPrice - seen.price;
}
