import { describe, expect, it } from "vitest";
import { priceScaleOf } from "./scaleOfPrices";

describe("price scale of a request", () => {
  it("places the screen, my prices and the desk fair on one scale in ticks of the fair, one tick of margin each side", () => {
    const marks = priceScaleOf({ fair: 100, tick: 5, screenBid: 90, screenAsk: 115, myBid: 95, myAsk: 105 });

    expect(marks.map((mark) => [mark.mark, mark.ticksFromFair])).toEqual([
      ["screenBid", -2],
      ["myBid", -1],
      ["fair", 0],
      ["myAsk", 1],
      ["screenAsk", 3],
    ]);
    expect(marks.map((mark) => mark.percent)).toEqual([
      expect.closeTo(100 / 7, 9),
      expect.closeTo(200 / 7, 9),
      expect.closeTo(300 / 7, 9),
      expect.closeTo(400 / 7, 9),
      expect.closeTo(600 / 7, 9),
    ]);
  });

  it("leaves out the prices it does not have and keeps fractions of a tick", () => {
    const marks = priceScaleOf({ fair: 100, tick: 4, screenBid: null, screenAsk: 0, myBid: 98.8, myAsk: Number.NaN });

    expect(marks.map((mark) => [mark.mark, mark.ticksFromFair])).toEqual([
      ["myBid", -0.3],
      ["fair", 0],
    ]);
  });

  it("draws nothing without a fair value or a tick", () => {
    expect(priceScaleOf({ fair: 0, tick: 5, screenBid: 90, screenAsk: 110, myBid: 95, myAsk: 105 })).toEqual([]);
    expect(priceScaleOf({ fair: 100, tick: 0, screenBid: 90, screenAsk: 110, myBid: 95, myAsk: 105 })).toEqual([]);
  });

  it("orders equal prices by name so the scale never shuffles", () => {
    const marks = priceScaleOf({ fair: 100, tick: 5, screenBid: 95, screenAsk: null, myBid: 95, myAsk: null });

    expect(marks.map((mark) => mark.mark)).toEqual(["myBid", "screenBid", "fair"]);
  });
});
