import { describe, expect, it } from "vitest";
import { listedExpiryOf, nearestListedStrikesOf, type PriceRequestWords, readPriceRequest } from "./priceRequestWords";

const asked = (text: string) => readPriceRequest(text).request;

const request = (values: Partial<PriceRequestWords>): PriceRequestWords => ({
  side: null,
  contracts: null,
  underlying: null,
  expiry: null,
  strike: null,
  right: null,
  ...values,
});

describe("a price request typed in words", () => {
  it.each([
    [
      "buy 10 BTC Dec 70k calls",
      request({
        side: "Buy",
        contracts: 10,
        underlying: "BTC",
        expiry: { month: 12, day: null, year: null },
        strike: 70_000,
        right: "Call",
      }),
    ],
    [
      "sell 2 eth 26 dec 3000 put",
      request({
        side: "Sell",
        contracts: 2,
        underlying: "ETH",
        expiry: { month: 12, day: 26, year: null },
        strike: 3_000,
        right: "Put",
      }),
    ],
    [
      "BTC 25DEC26 70000C",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: 2026 }, strike: 70_000, right: "Call" }),
    ],
    [
      "BTC-25DEC26-70000-C",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: 2026 }, strike: 70_000, right: "Call" }),
    ],
    [
      "I want to buy 5 contracts of the SOL march 2027 150 calls",
      request({
        side: "Buy",
        contracts: 5,
        underlying: "SOL",
        expiry: { month: 3, day: null, year: 2027 },
        strike: 150,
        right: "Call",
      }),
    ],
    [
      "buy btc dec 25 2026 2.5k p",
      request({
        side: "Buy",
        underlying: "BTC",
        expiry: { month: 12, day: 25, year: 2026 },
        strike: 2_500,
        right: "Put",
      }),
    ],
    [
      "x3 btc dec 25 26 70k c",
      request({
        contracts: 3,
        underlying: "BTC",
        expiry: { month: 12, day: 25, year: 2026 },
        strike: 70_000,
        right: "Call",
      }),
    ],
    [
      "BTC 2026-12-25 70000 call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: 2026 }, strike: 70_000, right: "Call" }),
    ],
    [
      "buy 10 DOGE dec 0.18 calls",
      request({
        side: "Buy",
        contracts: 10,
        underlying: "DOGE",
        expiry: { month: 12, day: null, year: null },
        strike: 0.18,
        right: "Call",
      }),
    ],
  ])("reads %s in English", (text, expected) => {
    expect(asked(text)).toEqual(expected);
    expect(readPriceRequest(text).missing).toEqual([]);
  });

  it.each([
    [
      "Achat de 5 calls ETH 26 déc. 3 000",
      request({
        side: "Buy",
        contracts: 5,
        underlying: "ETH",
        expiry: { month: 12, day: 26, year: null },
        strike: 3_000,
        right: "Call",
      }),
    ],
    [
      "je vends 3 puts BTC mars 2027 60k",
      request({
        side: "Sell",
        contracts: 3,
        underlying: "BTC",
        expiry: { month: 3, day: null, year: 2027 },
        strike: 60_000,
        right: "Put",
      }),
    ],
    [
      "j’achète 2 contrats BTC décembre 70 000 call",
      request({
        side: "Buy",
        contracts: 2,
        underlying: "BTC",
        expiry: { month: 12, day: null, year: null },
        strike: 70_000,
        right: "Call",
      }),
    ],
    [
      "vente 1 lot SOL 26 juin 2027 180 put",
      request({
        side: "Sell",
        contracts: 1,
        underlying: "SOL",
        expiry: { month: 6, day: 26, year: 2027 },
        strike: 180,
        right: "Put",
      }),
    ],
    [
      "acheter 4 BTC fevr 65k c",
      request({
        side: "Buy",
        contracts: 4,
        underlying: "BTC",
        expiry: { month: 2, day: null, year: null },
        strike: 65_000,
        right: "Call",
      }),
    ],
    [
      "achat 1 eth août 2,5k put",
      request({
        side: "Buy",
        contracts: 1,
        underlying: "ETH",
        expiry: { month: 8, day: null, year: null },
        strike: 2_500,
        right: "Put",
      }),
    ],
  ])("reads %s in French", (text, expected) => {
    expect(asked(text)).toEqual(expected);
    expect(readPriceRequest(text).missing).toEqual([]);
  });

  it("names what is missing and keeps what it could not read", () => {
    expect(readPriceRequest("buy 10 calls").missing).toEqual(["underlying", "expiry", "strike"]);
    expect(readPriceRequest("BTC dec 70k").missing).toEqual(["right"]);
    expect(readPriceRequest("").missing).toEqual(["underlying", "expiry", "strike", "right"]);
    expect(readPriceRequest("buy BTC dec 70k calls asap").unread).toEqual(["asap"]);
  });

  it("notices a strategy, which the ticket builds, and keeps the first strike", () => {
    const spread = readPriceRequest("buy BTC dec 70k/75k call spread");

    expect(spread.asksForAStrategy).toBe(true);
    expect(spread.request.strike).toBe(70_000);
    expect(readPriceRequest("buy BTC dec 70k call").asksForAStrategy).toBe(false);
  });
});

describe("the listed expiry of a request", () => {
  const listed = ["2026-12-23", "2026-12-25", "2026-12-26", "2027-01-29", "2027-12-31"];
  const now = Date.UTC(2026, 11, 22, 10);

  it("is the nearest listed expiry of the month asked for, still trading", () => {
    expect(listedExpiryOf("BTC", { month: 12, day: null, year: null }, listed, now)).toBe("2026-12-23");
    expect(listedExpiryOf("BTC", { month: 1, day: null, year: null }, listed, now)).toBe("2027-01-29");
  });

  it("follows the day and the year when they are given", () => {
    expect(listedExpiryOf("BTC", { month: 12, day: 26, year: null }, listed, now)).toBe("2026-12-26");
    expect(listedExpiryOf("BTC", { month: 12, day: null, year: 2027 }, listed, now)).toBe("2027-12-31");
    expect(listedExpiryOf("BTC", { month: 12, day: 24, year: null }, listed, now)).toBeNull();
  });

  it("never returns an expiry that stopped trading", () => {
    expect(listedExpiryOf("BTC", { month: 12, day: 23, year: 2026 }, listed, Date.UTC(2026, 11, 23, 9))).toBeNull();
  });
});

describe("listed strikes near the one asked for", () => {
  it("names the closest ones in order", () => {
    expect(nearestListedStrikesOf(71_000, [60_000, 65_000, 70_000, 72_000, 80_000])).toEqual([70_000, 72_000]);
    expect(nearestListedStrikesOf(1, [])).toEqual([]);
  });
});

describe("the edges of a price request typed in words", () => {
  it("reads a dot or a comma between words as a space, and keeps a decimal mark", () => {
    expect(asked("buy btc.dec 70k.call")).toEqual(
      request({
        side: "Buy",
        underlying: "BTC",
        expiry: { month: 12, day: null, year: null },
        strike: 70_000,
        right: "Call",
      }),
    );
    expect(asked("sell eth,dec,3000,put")).toEqual(
      request({
        side: "Sell",
        underlying: "ETH",
        expiry: { month: 12, day: null, year: null },
        strike: 3_000,
        right: "Put",
      }),
    );
    expect(asked("eth dec 2,5 contracts 3000 put").contracts).toBe(2.5);
  });

  it("takes a four-digit number after the month as its year only between 2020 and 2040", () => {
    expect(asked("btc 25 dec 2020 70k call").expiry).toEqual({ month: 12, day: 25, year: 2020 });
    expect(asked("btc 25 dec 2040 70k call").expiry).toEqual({ month: 12, day: 25, year: 2040 });
    expect(asked("btc dec 2019 call")).toEqual(
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 2019, right: "Call" }),
    );
    expect(asked("btc dec 2041 call")).toEqual(
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 2041, right: "Call" }),
    );
  });

  it("reads the year of a compact date in two or four digits", () => {
    expect(asked("btc 25dec26 70k call").expiry).toEqual({ month: 12, day: 25, year: 2026 });
    expect(asked("btc 25dec2026 70k call").expiry).toEqual({ month: 12, day: 25, year: 2026 });
  });

  it("reads the right written after a strike in thousands", () => {
    expect(asked("btc dec 70kc")).toEqual(
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 70_000, right: "Call" }),
    );
    expect(asked("btc dec 65kp")).toEqual(
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 65_000, right: "Put" }),
    );
  });

  it.each([
    ["btc 1 dec 70k call", { day: 1, contracts: null }],
    ["btc 31 dec 70k call", { day: 31, contracts: null }],
    ["btc 32 dec 70k call", { day: null, contracts: 32 }],
    ["btc 0 dec 70k call", { day: null, contracts: 0 }],
    ["btc dec 1 70k call", { day: 1, contracts: null }],
    ["btc dec 31 70k call", { day: 31, contracts: null }],
    ["btc dec 32 70k call", { day: null, contracts: 32 }],
  ])("reads in %s a day of the month only between 1 and 31", (text, { day, contracts }) => {
    expect(asked(text)).toEqual(
      request({ underlying: "BTC", expiry: { month: 12, day, year: null }, strike: 70_000, right: "Call", contracts }),
    );
  });

  it.each([
    ["buy sell btc", request({ side: "Buy", underlying: "BTC" }), ["sell"]],
    ["call put btc", request({ right: "Call", underlying: "BTC" }), ["put"]],
    ["dec jan btc", request({ expiry: { month: 12, day: null, year: null }, underlying: "BTC" }), ["jan"]],
    ["70k 80k btc", request({ strike: 70_000, underlying: "BTC" }), ["80k"]],
    ["70000c 80000c btc", request({ strike: 70_000, right: "Call", underlying: "BTC" }), ["80000c"]],
    ["btc 70k 500", request({ strike: 70_000, underlying: "BTC" }), ["500"]],
    ["x3 x4 btc", request({ contracts: 3, underlying: "BTC" }), ["x4"]],
    ["btc eth", request({ underlying: "BTC" }), ["eth"]],
    [
      "x3 4 lots btc dec 70k call",
      request({
        underlying: "BTC",
        expiry: { month: 12, day: null, year: null },
        strike: 70_000,
        right: "Call",
        contracts: 3,
      }),
      ["4"],
    ],
    [
      "5 contracts 10 contracts btc dec 70k call",
      request({
        underlying: "BTC",
        expiry: { month: 12, day: null, year: null },
        strike: 70_000,
        right: "Call",
        contracts: 5,
      }),
      ["10"],
    ],
    [
      "btc dec jan 15 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 70_000, right: "Call" }),
      ["jan", "15"],
    ],
    [
      "btc dec jan 2027 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 70_000, right: "Call" }),
      ["jan", "2027"],
    ],
    [
      "btc dec jan 15 2027 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 70_000, right: "Call" }),
      ["jan", "15", "2027"],
    ],
    [
      "btc dec jan 15 27 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 70_000, right: "Call" }),
      ["jan", "15", "27"],
    ],
    [
      "btc 25 dec 30 jan 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: null }, strike: 70_000, right: "Call" }),
      ["30", "jan"],
    ],
    [
      "btc dec 25 jan 15 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: null }, strike: 70_000, right: "Call" }),
      ["jan", "15"],
    ],
    [
      "btc dec 25 15jan2027 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: null }, strike: 70_000, right: "Call" }),
      ["15jan2027"],
    ],
    [
      "btc dec jan 15 35 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: null, year: null }, strike: 70_000, right: "Call" }),
      ["jan", "15", "35"],
    ],
    [
      "btc 25 dec 15 jan 35 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: null }, strike: 70_000, right: "Call" }),
      ["15", "jan", "35"],
    ],
    [
      "x3 btc dec jan 15 35 70k call",
      request({
        underlying: "BTC",
        expiry: { month: 12, day: null, year: null },
        strike: 70_000,
        right: "Call",
        contracts: 3,
      }),
      ["jan", "15", "35"],
    ],
    [
      "btc 25dec 15jan 35 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: null }, strike: 70_000, right: "Call" }),
      ["15jan", "35"],
    ],
    [
      "x3 btc 25dec26 15jan 35 70k call",
      request({
        underlying: "BTC",
        expiry: { month: 12, day: 25, year: 2026 },
        strike: 70_000,
        right: "Call",
        contracts: 3,
      }),
      ["15jan", "35"],
    ],
    [
      "btc dec 25 jan 5 26 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: null }, strike: 70_000, right: "Call" }),
      ["jan", "5", "26"],
    ],
    [
      "btc 25dec26 5 15jan27 70k call",
      request({
        underlying: "BTC",
        expiry: { month: 12, day: 25, year: 2026 },
        strike: 70_000,
        right: "Call",
        contracts: 5,
      }),
      ["15jan27"],
    ],
    [
      "btc 25dec26 jan 2027 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: 2026 }, strike: 70_000, right: "Call" }),
      ["jan", "2027"],
    ],
    [
      "btc 25 dec 26 jan 5 27 70k call",
      request({ underlying: "BTC", expiry: { month: 12, day: 25, year: null }, strike: 70_000, right: "Call" }),
      ["26", "jan", "5", "27"],
    ],
  ])("keeps the first answer of %s and tells the other one was not read", (text, expected, unread) => {
    expect(readPriceRequest(text)).toMatchObject({ request: expected, unread });
  });

  it.each([
    ["sol call strike 60 5 contracts", 60, 5],
    ["sol call strike 60", 60, null],
    ["5 sol call strike 60", 60, 5],
  ])("reads in %s the number after the word strike as the strike, however small", (text, strike, contracts) => {
    expect(asked(text)).toEqual(request({ underlying: "SOL", right: "Call", strike, contracts }));
  });

  it("ignores repeated spaces and keeps the words it could not read", () => {
    const read = readPriceRequest("buy   btc  dec  70k  call zebra");

    expect(read.request).toEqual(
      request({
        side: "Buy",
        underlying: "BTC",
        expiry: { month: 12, day: null, year: null },
        strike: 70_000,
        right: "Call",
      }),
    );
    expect(read.unread).toEqual(["zebra"]);
    expect(read.missing).toEqual([]);
  });
});

describe("a quantity written just before a complete date", () => {
  it.each(["buy 5 25dec26 btc 70k call", "buy 5 2026-12-25 btc 70k call"])("%s", (text) => {
    expect(readPriceRequest(text)).toMatchObject({
      request: { contracts: 5, expiry: { month: 12, day: 25, year: 2026 }, strike: 70_000 },
      unread: [],
    });
  });
});

describe("a second date, however it is written", () => {
  const firstDates = [
    "dec",
    "25 dec",
    "dec 25",
    "dec 2026",
    "25 dec 26",
    "dec 25 26",
    "25dec 26",
    "25dec26",
    "2026-12-25",
  ];
  const secondDates = [
    ...["jan", "jan 5", "5 jan", "15jan", "jan 2027", "jan35", "jan 5 27", "15 jan 35", "jan 15 35"],
    ...["15jan 35", "15jan 2027", "15jan27", "15 jan27", "2027-01-15"],
  ];

  it.each(secondDates)("%s changes neither the quantity nor the strike and is told as unread", (secondDate) => {
    for (const firstDate of firstDates) {
      const text = `btc ${firstDate} ${secondDate} 5 contracts 70k call`;
      const { request: read, unread } = readPriceRequest(text);

      expect(read, text).toMatchObject({ contracts: 5, strike: 70_000, right: "Call", expiry: { month: 12 } });
      expect(unread, text).not.toEqual([]);
    }
  });
});

describe("a quantity written after a second date", () => {
  it.each([
    ["btc 25dec26 15jan27 5 70k call", ["15jan27"]],
    ["btc 25dec26 2027-01-15 5 70k call", ["2027-01-15"]],
    ["btc 25dec26 jan 15 5 70k call", ["jan", "15"]],
    ["btc 25dec26 15jan27 40 70k call", ["15jan27"]],
  ])("is kept in %s", (text, unread) => {
    const read = readPriceRequest(text);

    expect(read.request).toMatchObject({ contracts: text.includes(" 40 ") ? 40 : 5, strike: 70_000 });
    expect(read.unread).toEqual(unread);
  });
});
