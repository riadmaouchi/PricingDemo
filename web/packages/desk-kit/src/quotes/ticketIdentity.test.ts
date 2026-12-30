import type { QuotedOptionRequest } from "./quoteStreams";
import { staysOnTheSameTicket, ticketKeyOf } from "./ticketIdentity";

const call: QuotedOptionRequest = {
  optionId: "c-60",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
};
const spreadUpTo = (optionId: string, strike: number): QuotedOptionRequest => ({
  ...call,
  strategy: {
    kind: "CallSpread",
    legs: [
      { optionId: "c-60", strike: 60_000, right: "Call", ratio: 1, direction: "Buy" },
      { optionId, strike, right: "Call", ratio: 1, direction: "Sell" },
    ],
  },
});
const asking = (contracts: number): QuotedOptionRequest => ({ ...call, asked: { side: "Buy", contracts } });

describe("ticket of an option asked again", () => {
  it("stays the same for the same option, whatever its side", () => {
    expect(staysOnTheSameTicket(call, { ...call, side: "Sell" })).toBe(true);
    expect(staysOnTheSameTicket(asking(2), call)).toBe(true);
    expect(staysOnTheSameTicket(asking(2), asking(2))).toBe(true);
  });

  it("is another one for another option, package or quantity", () => {
    expect(staysOnTheSameTicket(call, { ...call, optionId: "c-70" })).toBe(false);
    expect(staysOnTheSameTicket(call, spreadUpTo("c-70", 70_000))).toBe(false);
    expect(staysOnTheSameTicket(spreadUpTo("c-70", 70_000), call)).toBe(false);
    expect(staysOnTheSameTicket(spreadUpTo("c-70", 70_000), spreadUpTo("c-80", 80_000))).toBe(false);
    expect(staysOnTheSameTicket(asking(2), asking(3))).toBe(false);
    expect(new Set([call, asking(2), asking(3), spreadUpTo("c-70", 70_000)].map(ticketKeyOf)).size).toBe(4);
  });
});
