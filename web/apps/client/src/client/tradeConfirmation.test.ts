import type { OwnRequest } from "./OwnTrades";
import { confirmationFileNameOf, confirmationPageOf, tradeConfirmationOf, utcInstantOf } from "./tradeConfirmation";

const spread: OwnRequest = {
  requestId: "r1",
  strategyName: "Call spread",
  underlyingSymbol: "BTC",
  legs: [
    {
      optionId: "o1",
      underlyingSymbol: "BTC",
      expiryDate: "2027-01-29",
      strike: 62_000,
      right: "Call",
      ratio: 1,
      direction: "Buy",
    },
    {
      optionId: "o2",
      underlyingSymbol: "BTC",
      expiryDate: "2027-01-29",
      strike: 65_000,
      right: "Put",
      ratio: 2,
      direction: "Sell",
    },
  ],
  quantity: 3,
  requestedAt: "2026-12-17T09:00:00Z",
  settledAt: "2026-12-17T09:05:00Z",
  tradedAt: "2026-12-17T23:59:58.250+00:00",
  outcome: "Traded",
  tradeId: "t1",
  tradeSide: "Buy",
  tradePrice: 100,
  rejectionReason: null,
};

function confirmed(request: OwnRequest) {
  const confirmation = tradeConfirmationOf(request);
  if (confirmation === null) {
    throw new Error("the trade has no confirmation");
  }
  return confirmation;
}

const legsOf = (request: OwnRequest) =>
  confirmed(request).legs.map((leg) => [leg.side, leg.contracts, leg.strike, leg.right]);

describe("the confirmation of a trade", () => {
  it("tells each leg as the client traded it, with its contracts", () => {
    expect(legsOf(spread)).toEqual([
      ["Buy", 3, 62_000, "Call"],
      ["Sell", 6, 65_000, "Put"],
    ]);
    expect(legsOf({ ...spread, tradeSide: "Sell" })).toEqual([
      ["Sell", 3, 62_000, "Call"],
      ["Buy", 6, 65_000, "Put"],
    ]);
    expect([confirmed(spread).side, confirmed({ ...spread, tradeSide: "Sell" }).side]).toEqual(["Buy", "Sell"]);
  });

  it("counts the premium paid, received by a seller, over the units of the contract", () => {
    expect(confirmed(spread).premiumPaid).toBe(300);
    expect(confirmed({ ...spread, tradeSide: "Sell" }).premiumPaid).toBe(-300);
    expect(confirmed({ ...spread, tradePrice: -20 }).premiumPaid).toBe(-60);
    expect(confirmed({ ...spread, underlyingSymbol: "SPX" }).premiumPaid).toBe(30_000);
  });

  it("exists only for a trade whose terms and instant are known", () => {
    expect(tradeConfirmationOf({ ...spread, outcome: "Rejected" })).toBeNull();
    expect(tradeConfirmationOf({ ...spread, tradeId: null })).toBeNull();
    expect(tradeConfirmationOf({ ...spread, tradedAt: undefined })).toBeNull();
    expect(tradeConfirmationOf({ ...spread, tradePrice: null })).toBeNull();
    expect(tradeConfirmationOf({ ...spread, tradeSide: null })).toBeNull();
    expect(confirmed({ ...spread, tradePrice: 0 }).price).toBe(0);
  });

  it("dates the trade and its file in universal time, by the trade and not by its settlement", () => {
    const confirmation = confirmed({ ...spread, tradedAt: "2026-12-18T00:59:58+01:00" });
    expect(utcInstantOf(confirmation.tradedAt)).toBe("2026-12-17 23:59:58 UTC");
    expect(confirmationFileNameOf(confirmation)).toBe("trade-confirmation-2026-12-17-t1.html");
  });

  it("writes a page that shows every value as text, never as markup", () => {
    const hostile = "<img src=x onerror=alert(1)>";
    const written = confirmationPageOf({
      language: "fr",
      title: "Confirmation",
      rows: [
        ["Prix", "100 USD"],
        ["Stratégie", hostile],
      ],
      notes: ["Première note", hostile],
    });
    const page = new DOMParser().parseFromString(written, "text/html");

    expect(written.startsWith("<!doctype html>\n<html")).toBe(true);
    expect([page.documentElement.lang, page.title, page.querySelector("h1")?.textContent]).toEqual([
      "fr",
      "Confirmation",
      "Confirmation",
    ]);
    expect(page.head.firstElementChild?.getAttribute("charset")).toBe("utf-8");
    expect(page.querySelector("style")?.textContent).toContain("border-collapse");
    expect([...page.querySelectorAll("tr")].map((row) => [...row.children].map((cell) => cell.textContent))).toEqual([
      ["Prix", "100 USD"],
      ["Stratégie", hostile],
    ]);
    expect(page.querySelector("th")?.getAttribute("scope")).toBe("row");
    expect([...page.querySelectorAll("p")].map((note) => note.textContent)).toEqual(["Première note", hostile]);
    expect(page.querySelector("img, script")).toBeNull();
  });
});
