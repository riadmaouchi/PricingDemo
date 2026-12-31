import * as fc from "fast-check";
import { contractsWithin } from "./tradeIdeas";

describe("size of an idea within a budget", () => {
  const costs = fc.double({ min: 0.01, max: 1_000_000, noNaN: true });
  const budgets = fc.double({ min: 1, max: 10_000_000, noNaN: true });

  it("never costs more than the client wants to spend", () => {
    fc.assert(
      fc.property(budgets, costs, fc.constantFrom("BTC", "SPX"), (budget, cost, symbol) => {
        expect(contractsWithin(budget, cost, symbol) * cost).toBeLessThanOrEqual(budget * (1 + 1e-6));
      }),
    );
  });

  it("is whole contracts on an index, and nothing only when one step is too dear", () => {
    fc.assert(
      fc.property(budgets, costs, (budget, cost) => {
        const contracts = contractsWithin(budget, cost, "SPX");

        expect(Number.isInteger(contracts)).toBe(true);
        expect(contracts === 0).toBe(budget / cost < 1);
      }),
    );
  });
});
