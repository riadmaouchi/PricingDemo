export type PriceMark = "screenBid" | "myBid" | "fair" | "myAsk" | "screenAsk";

export type ScaleMark = { mark: PriceMark; price: number; ticksFromFair: number; percent: number };

export type PriceScaleInputs = {
  fair: number;
  tick: number;
  screenBid: number | null;
  screenAsk: number | null;
  myBid: number | null;
  myAsk: number | null;
};

const isPrice = (value: number | null): value is number => value !== null && Number.isFinite(value) && value > 0;

export function priceScaleOf(inputs: PriceScaleInputs): ScaleMark[] {
  if (!isPrice(inputs.fair) || !isPrice(inputs.tick)) {
    return [];
  }
  const prices: [PriceMark, number | null][] = [
    ["screenBid", inputs.screenBid],
    ["myBid", inputs.myBid],
    ["fair", inputs.fair],
    ["myAsk", inputs.myAsk],
    ["screenAsk", inputs.screenAsk],
  ];
  const known = prices
    .filter((entry): entry is [PriceMark, number] => isPrice(entry[1]))
    .map(([mark, price]) => ({
      mark,
      price,
      ticksFromFair: Math.round(((price - inputs.fair) / inputs.tick) * 10) / 10,
    }));
  const ticks = known.map((entry) => entry.ticksFromFair);
  const lowest = Math.min(...ticks) - 1;
  const span = Math.max(...ticks) + 1 - lowest;
  return known
    .map((entry) => ({ ...entry, percent: ((entry.ticksFromFair - lowest) / span) * 100 }))
    .sort((left, right) => left.price - right.price || left.mark.localeCompare(right.mark));
}
