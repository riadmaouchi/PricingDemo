import type { TraderBoard } from "../chains/traderBoard";
import { applyTraderBoardMessage } from "../chains/traderBoard";
import { traderBoardMessage } from "../chains/traderBoardMessages.testkit";
import { indicativePremiumOf, takenFrom } from "./indicativePremium";
import type { PayoffLeg } from "./payoff";

function boardWith(values: Parameters<typeof traderBoardMessage>[0]["values"]): TraderBoard {
  const application = applyTraderBoardMessage(null, traderBoardMessage(values ? { values } : {}));
  if (!("board" in application)) {
    throw new Error("the board was not applied");
  }
  return application.board;
}

const call: PayoffLeg = { strike: 60_000, right: "Call", ratio: 1, direction: "Buy" };
const put: PayoffLeg = { strike: 60_000, right: "Put", ratio: 2, direction: "Buy" };
const board = boardWith({ BidPrice: [100, 40], AskPrice: [120, 50], TheoreticalValue: [110, 45] });

describe("price expected before the firm one", () => {
  it("pays the asks of what is bought and receives the bids of what is sold", () => {
    expect(indicativePremiumOf([call, put], board)).toBe(120 + 2 * 50);
    expect(indicativePremiumOf([call, { ...put, direction: "Sell" }], board)).toBe(120 - 2 * 40);
    expect(indicativePremiumOf(takenFrom("Sell", [call, put]), board)).toBe(-100 - 2 * 40);
  });

  it("uses the value of the desk where the screen shows no price", () => {
    const withoutAsk = boardWith({ BidPrice: [100, 40], AskPrice: [0, 50], TheoreticalValue: [110, 45] });

    expect(indicativePremiumOf([call], withoutAsk)).toBe(110);
  });

  it("expects nothing for an option without any price or that the chain does not list", () => {
    const withoutPrice = boardWith({ BidPrice: [0, 0], AskPrice: [0, 0], TheoreticalValue: [0, 0] });

    expect(indicativePremiumOf([call], withoutPrice)).toBeNull();
    expect(indicativePremiumOf([{ ...call, strike: 61_000 }], board)).toBeNull();
  });

  it("leaves the package as it is for a buyer and turns every leg for a seller", () => {
    const spread: PayoffLeg[] = [call, { ...call, strike: 65_000, direction: "Sell" }];

    expect(takenFrom("Buy", spread)).toBe(spread);
    expect(takenFrom("Sell", spread).map((leg) => leg.direction)).toEqual(["Sell", "Buy"]);
  });
});
