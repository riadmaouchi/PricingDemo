import { render } from "@testing-library/react";
import i18next from "i18next";
import { describeExpiry } from "../chains/expiryCalendar";
import { formattersFor } from "../i18n/deskLanguage";
import { addQuoteMessages } from "../i18n/quoteMessages";
import type { QuotedOptionRequest } from "./quoteStreams";
import { TicketIntent } from "./TicketIntent";

addQuoteMessages();

const formatters = formattersFor("fr");
const laterExpiry = "2099-01-30";
const contracts = formatters.amount.format(1_500);
const expiry = describeExpiry(laterExpiry, formatters.expiry);

function told(intent: Partial<QuotedOptionRequest>, laterExpiryDate: string | null = laterExpiry) {
  const option: QuotedOptionRequest = {
    optionId: "put-60000",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: 60_000,
    right: "Put",
    ...intent,
  };
  const { container } = render(<TicketIntent option={option} laterExpiryDate={laterExpiryDate} />);
  return [...container.querySelectorAll("p.quote-closing-hint")].map((line) => line.textContent);
}

describe("why a price ticket was opened", () => {
  it.each([
    ["closes", "Buy", "quotes.closing.buy"],
    ["closes", "Sell", "quotes.closing.sell"],
    ["asked", "Buy", "quotes.asked.buy"],
    ["asked", "Sell", "quotes.asked.sell"],
    ["rolls", "Buy", "quotes.rolling.buy"],
    ["rolls", "Sell", "quotes.rolling.sell"],
  ] as const)("tells what a ticket that %s with a %s does", (intent, side, message) => {
    expect(told({ [intent]: { side, contracts: 1_500 } })).toEqual([i18next.t(message, { contracts, expiry })]);
  });

  it("says that a position cannot be rolled without a later expiry", () => {
    expect(told({ rolls: { side: "Buy", contracts: 4 } }, null)).toEqual([i18next.t("quotes.rolling.noLaterExpiry")]);
  });

  it("says nothing of a ticket opened from the chain, nor of a size typed without a side", () => {
    expect(told({})).toEqual([]);
    expect(told({ asked: { side: null, contracts: 2 } })).toEqual([]);
  });
});
