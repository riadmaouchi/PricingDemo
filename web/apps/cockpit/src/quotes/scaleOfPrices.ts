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

export type ScaleRange = { lowestTicks: number; spanInTicks: number };

export function scaleRangeOf(ticksFromFair: readonly number[]): ScaleRange {
  const lowestTicks = Math.min(...ticksFromFair) - 1;
  return { lowestTicks, spanInTicks: Math.max(...ticksFromFair) + 1 - lowestTicks };
}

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
  const { lowestTicks, spanInTicks } = scaleRangeOf(known.map((entry) => entry.ticksFromFair));
  return known
    .map((entry) => ({ ...entry, percent: ((entry.ticksFromFair - lowestTicks) / spanInTicks) * 100 }))
    .sort((left, right) => left.price - right.price || left.mark.localeCompare(right.mark));
}
