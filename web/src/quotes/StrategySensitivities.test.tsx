import { render, screen, within } from "@testing-library/react";
import type { TraderBoard } from "../chains/traderBoard";
import { StrategySensitivities } from "./StrategySensitivities";

const boardWith = (overrides: Partial<TraderBoard> = {}) =>
  ({
    Composition: { OptionIds: ["c90", "c100"], IsCall: [true, true], Strikes: [90_000, 100_000] },
    MeasureNames: ["Delta", "Gamma", "Vega", "Theta"],
    Measures: [
      [0.6, 0.3],
      [0, 0],
      [400, 200],
      [-3_650, -1_825],
    ],
    Forward: 100_000,
    SpotPrice: 99_000,
    ...overrides,
  }) as unknown as TraderBoard;

const callSpread = [
  { strike: 90_000, right: "Call", ratio: 1, direction: "Buy" },
  { strike: 100_000, right: "Call", ratio: 1, direction: "Sell" },
] as const;

describe("what moves the value of a strategy, in words", () => {
  it("says what one percent of the forward, a volatility point and a day gain or lose", () => {
    render(<StrategySensitivities legs={callSpread} board={boardWith()} quantity={1} />);

    const sensitivities = screen.getByRole("region", { name: "Ce qui fait bouger sa valeur" });
    const rows = within(sensitivities).getAllByRole("definition");
    expect(within(sensitivities).getByText("Le sous-jacent monte de 1 % (1 000,00)")).toBeInTheDocument();
    expect(rows.map((row) => row.textContent)).toEqual([
      "gain d'environ 300,00",
      "perte d'environ 300,00",
      "gain d'environ 2,00",
      "perte d'environ 5,00",
    ]);
    expect(rows[1]).toHaveClass("payoff-summary-loss");
    expect(rows[0]).toHaveClass("payoff-summary-gain");
  });

  it("reads the spot when the chain has no forward, and says nothing without a price or a leg on the board", () => {
    const { rerender } = render(
      <StrategySensitivities legs={callSpread} board={boardWith({ Forward: Number.NaN })} quantity={1} />,
    );
    expect(screen.getByText("Le sous-jacent monte de 1 % (990,00)")).toBeInTheDocument();

    rerender(
      <StrategySensitivities legs={callSpread} board={boardWith({ Forward: Number.NaN, SpotPrice: 0 })} quantity={1} />,
    );
    expect(screen.queryByRole("region")).not.toBeInTheDocument();

    rerender(
      <StrategySensitivities
        legs={[{ strike: 95_000, right: "Call", ratio: 1, direction: "Buy" }]}
        board={boardWith()}
        quantity={1}
      />,
    );
    expect(screen.queryByRole("region")).not.toBeInTheDocument();
  });
});
