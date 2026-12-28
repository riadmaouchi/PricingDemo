import { fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import * as downloads from "./download";
import type { OwnRequest } from "./OwnTrades";
import { TradeConfirmationButton } from "./TradeConfirmationButton";

const sold: OwnRequest = {
  requestId: "r1",
  strategyName: "Call",
  underlyingSymbol: "DOGE",
  legs: [
    {
      optionId: "o1",
      underlyingSymbol: "DOGE",
      expiryDate: "2027-01-29",
      strike: 0.175,
      right: "Call",
      ratio: 1,
      direction: "Buy",
    },
  ],
  quantity: 1_000,
  requestedAt: "2026-12-17T09:00:00Z",
  settledAt: "2026-12-17T09:05:00Z",
  tradedAt: "2026-12-17T09:01:00Z",
  outcome: "Traded",
  tradeId: "t1",
  tradeSide: "Sell",
  tradePrice: 0.0012,
  rejectionReason: null,
};

const button = () => screen.queryByRole("button", { name: i18next.t("tradeConfirmation.download") });

function savedRowsOf(request: OwnRequest) {
  const saved = vi.spyOn(downloads, "download").mockImplementation(() => undefined);
  render(<TradeConfirmationButton request={request} />);
  fireEvent.click(button() as HTMLElement);
  const [page = "", type, fileName] = saved.mock.calls[0] ?? [];
  const rows = [...new DOMParser().parseFromString(page, "text/html").querySelectorAll("tr")].map((row) =>
    [...row.children].map((cell) => cell.textContent),
  );
  return { rows: Object.fromEntries(rows), type, fileName, page };
}

describe("downloading the confirmation of a trade", () => {
  afterEach(() => vi.restoreAllMocks());

  it("saves a page with the terms of the trade, its small price unrounded and the premium received", () => {
    const { rows, type, fileName, page } = savedRowsOf(sold);

    expect([type, fileName]).toEqual(["text/html", "trade-confirmation-2026-12-17-t1.html"]);
    expect(rows).toMatchObject({
      [i18next.t("tradeConfirmation.trade")]: "t1",
      [i18next.t("tradeConfirmation.tradedAt")]: "2026-12-17 09:01:00 UTC",
      [i18next.t("tradeConfirmation.side")]: i18next.t("trades.sides.Sell"),
      [i18next.t("tradeConfirmation.price")]: "0,0012 USD",
      [i18next.t("tradeConfirmation.premiumReceived")]: "1,2 USD",
    });
    expect(rows[i18next.t("tradeConfirmation.leg", { position: 1 })]).toMatch(
      /^Vente 1\s000 × DOGE 2027-01-29 0,175 Call$/,
    );
    expect(page).toContain(i18next.t("tradeConfirmation.optionsOnly"));
  });

  it("tells a buyer what it pays", () => {
    expect(savedRowsOf({ ...sold, tradeSide: "Buy" }).rows).toMatchObject({
      [i18next.t("tradeConfirmation.premiumPaid")]: "1,2 USD",
    });
  });

  it("offers nothing for a request that did not trade", () => {
    render(<TradeConfirmationButton request={{ ...sold, outcome: "Expired" }} />);
    expect(button()).toBeNull();
  });
});
