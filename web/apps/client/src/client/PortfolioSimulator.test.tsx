import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it, vi } from "vitest";
import { PortfolioSimulator } from "./PortfolioSimulator";
import { costOf, portfolioRiskOf, spotMovesInPercent } from "./portfolioSimulation";
import type { SimulatedOption } from "./simulatedOptions";

const now = Date.UTC(2026, 11, 3, 10);

function boardOf(underlying: string): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      UnderlyingSymbol: underlying,
      Forward: 60_000,
      Composition: {
        OptionIds: ["call", "put", "far"],
        IsCall: [true, false, true],
        Strikes: [60_000, 60_000, 70_000],
      },
      values: {
        BidPrice: [2_900, 2_900, 500],
        AskPrice: [3_100, 3_100, 600],
        ModelVolatility: [0.5, 0.5, 0.5],
      },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the board was not applied");
  }
  return application.board;
}

const boards = new Map(["BTC", "ETH"].map((underlying) => [`${underlying}|2026-12-25`, boardOf(underlying)]));
const call: SimulatedOption = {
  optionId: "call",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
  netContracts: 1,
};
const soldCall = { ...call, netContracts: -1 };
const put: SimulatedOption = { ...call, optionId: "put", right: "Put" };
const farCall: SimulatedOption = { ...call, optionId: "far", strike: 70_000 };
const riskOf = (...lines: SimulatedOption[]) => {
  const risk = portfolioRiskOf(lines, boards, now);
  if (risk === null) {
    throw new Error("the risk was not measured");
  }
  return risk;
};
const gainAt = (risk: ReturnType<typeof riskOf>, move: number) =>
  risk.gainsBySpotMove[spotMovesInPercent.indexOf(move as 0)] ?? Number.NaN;

describe("risk of a portfolio with the options a client tries", () => {
  it("asks no collateral of a buyer, who loses at most what the option is worth", () => {
    const bought = riskOf(call);

    expect(bought.marginRequired).toBe(0);
    expect(bought.worstLoss).toBeLessThan(-2_000);
    expect(bought.worstLoss).toBeGreaterThan(-3_100);
    expect(gainAt(bought, 0)).toBe(0);
    expect(gainAt(bought, 15)).toBeGreaterThan(5_000);
    expect(bought.gainADayLater).toBeLessThan(0);
  });

  it("asks of a seller the worst debt over the moves, volatility included", () => {
    const sold = riskOf(soldCall);

    expect(sold.marginRequired).toBeGreaterThan(-gainAt(sold, 15));
    expect(sold.worstLoss).toBeLessThan(gainAt(sold, 15));
    expect(sold.gainADayLater).toBeCloseTo(-riskOf(call).gainADayLater, 8);
  });

  it("lets options of one underlying cover each other, never those of another", () => {
    const alone = riskOf(soldCall).marginRequired;

    expect(riskOf(soldCall, farCall).marginRequired).toBeLessThan(alone);
    expect(riskOf(soldCall, call).marginRequired).toBeCloseTo(0, 8);
    expect(riskOf(soldCall, { ...farCall, underlyingSymbol: "ETH" }).marginRequired).toBeCloseTo(alone, 8);
  });

  it("follows the quantity, and is not told while a chain is missing", () => {
    expect(riskOf({ ...put, netContracts: 3 }).worstLoss).toBeCloseTo(3 * riskOf(put).worstLoss, 6);
    expect(portfolioRiskOf([call, { ...call, expiryDate: "2027-01-29" }], boards, now)).toBeNull();
    expect(portfolioRiskOf([], boards, now)).toMatchObject({ worstLoss: 0, marginRequired: 0, gainADayLater: 0 });
  });

  it("costs the offer to a buyer and brings the bid to a seller", () => {
    expect(costOf({ ...call, netContracts: 2 }, boards)).toBe(6_200);
    expect(costOf(soldCall, boards)).toBe(-2_900);
    expect(costOf({ ...call, expiryDate: "2027-01-29" }, boards)).toBeNull();
  });
});

describe("simulator of the client portfolio", () => {
  const formatters = formattersFor("fr");
  const spaced = (text: string | null | undefined) => text?.replace(/\s/g, " ") ?? "";
  const open = (simulated: SimulatedOption[], held: SimulatedOption[] = []) => {
    const [onChange, onAsk] = [vi.fn(), vi.fn()];
    const view = render(
      <PortfolioSimulator
        held={held}
        simulated={simulated}
        boards={boards}
        now={now}
        onChange={onChange}
        onAsk={onAsk}
      />,
    );
    const changed = (current: SimulatedOption[]) => onChange.mock.lastCall?.[0](current);
    return { onChange, onAsk, changed, view };
  };

  it("says how to start while nothing is tried", () => {
    open([]);

    expect(screen.getByText(i18next.t("simulator.invitation"))).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("sets the risk of today beside the risk with the options tried", () => {
    open([soldCall], [call]);

    const cells = within(
      screen.getByRole("rowheader", { name: i18next.t("simulator.worstLoss") }).closest("tr") as HTMLElement,
    ).getAllByRole("cell");
    expect(spaced(cells[0]?.textContent)).toBe(spaced(formatters.priceChange.format(riskOf(call).worstLoss)));
    expect(cells[0]).toHaveAttribute("data-sign", "-1");
    expect(spaced(cells[1]?.textContent)).toBe(spaced(formatters.priceChange.format(0)));
    const measures = screen.getAllByRole("rowheader").map((measure) => measure.textContent);
    expect(measures).toHaveLength(9);
    expect(measures).toContain(i18next.t("simulator.ifThePriceMoves", { move: "+15" }));
  });

  it("changes the side and the quantity, takes an option out and asks its price", () => {
    const { changed, onChange, onAsk } = open([soldCall]);
    const [side, quantity] = [screen.getByRole("button", { name: /Changer de sens/ }), screen.getByRole("spinbutton")];
    expect(spaced(screen.getByRole("listitem").textContent)).toContain(
      spaced(i18next.t("simulator.receives", { amount: formatters.price.format(2_900) })),
    );

    fireEvent.click(side);
    expect(changed([soldCall, put])).toEqual([call, put]);
    fireEvent.change(quantity, { target: { value: "2.5" } });
    expect(changed([soldCall])).toEqual([{ ...soldCall, netContracts: -2.5 }]);
    fireEvent.change(quantity, { target: { value: "0" } });
    expect(onChange).toHaveBeenCalledTimes(2);
    fireEvent.click(screen.getByRole("button", { name: /^Retirer/ }));
    expect(changed([soldCall, put])).toEqual([put]);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("simulator.ask") }));
    expect(onAsk).toHaveBeenCalledWith(
      {
        optionId: "call",
        underlyingSymbol: "BTC",
        expiryDate: "2026-12-25",
        strike: 60_000,
        right: "Call",
        asked: { side: "Sell", contracts: 1 },
      },
      { underlyingSymbol: "BTC", expiryDate: "2026-12-25" },
    );
  });

  it("waits for the market of a chain it does not have yet, and asks nothing where no price can be asked", () => {
    render(
      <PortfolioSimulator
        held={[]}
        simulated={[{ ...put, expiryDate: "2027-01-29" }]}
        boards={boards}
        now={now}
        onChange={vi.fn()}
      />,
    );

    expect(screen.getByText(i18next.t("simulator.waiting"))).toBeInTheDocument();
    expect(screen.getAllByText("—").length).toBeGreaterThan(0);
    expect(screen.queryByRole("button", { name: i18next.t("simulator.ask") })).toBeNull();
  });
});
