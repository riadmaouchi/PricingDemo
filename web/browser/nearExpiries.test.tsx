import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { render, screen } from "@testing-library/react";

const strikes = [58_800, 59_600, 60_400, 61_200];
const contracts = [35, -120, -90, 50];
const expiries = [1, 2].map((days) => new Date(Date.now() + days * 86_400_000 - 3_600_000).toISOString().slice(0, 10));

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => {
  const boards = new Map<string, unknown>();
  return {
    useOptionChainStream: ({ expiryDate }: { expiryDate: string }) => {
      if (!boards.has(expiryDate)) {
        const application = applyTraderBoardMessage(
          null,
          traderBoardMessage({
            ExpiryDate: expiryDate,
            SpotPrice: 60_000,
            Forward: 60_000,
            Composition: {
              OptionIds: strikes.map((strike) => `${expiryDate}-${strike}`),
              IsCall: strikes.map((strike) => strike > 60_000),
              Strikes: strikes,
            },
            values: {
              Delta: [-0.1, -0.35, 0.35, 0.1],
              Gamma: strikes.map(() => 0.0004),
              Vega: strikes.map(() => 900),
              Theta: strikes.map(() => -18_000),
              ModelVolatility: strikes.map(() => 0.45),
            },
          }),
        );
        boards.set(expiryDate, "board" in application ? application.board : null);
      }
      return { board: boards.get(expiryDate) };
    },
  };
});
vi.mock("../apps/cockpit/src/positions/useDeskPositions", () => ({
  positionsRefreshInMilliseconds: 3_000,
  useDeskPositions: () => ({
    data: expiries.flatMap((expiryDate) =>
      strikes.map((strike, index) => ({
        optionId: `${expiryDate}-${strike}`,
        underlyingSymbol: "BTC",
        expiryDate,
        strike,
        right: strike > 60_000 ? "Call" : "Put",
        netQuantity: contracts[index],
        averageOpenPrice: 1_000,
        realizedProfitAndLoss: 0,
        tradeCount: 1,
        lastTradedAt: null,
      })),
    ),
  }),
}));

const { NearExpiries } = await import("../apps/cockpit/src/positions/NearExpiries");

it.each([840, 400])("shows what to hedge before each expiry whole in %i px", async (width) => {
  render(
    <div style={{ width, padding: 12 }}>
      <NearExpiries underlyingSymbol="BTC" />
    </div>,
  );

  const tables = await screen.findAllByRole("table");
  expect(tables.length).toBeGreaterThanOrEqual(2);
  for (const table of tables) {
    const section = table.parentElement as HTMLElement;
    expect(table.scrollWidth).toBeLessThanOrEqual(section.clientWidth);
  }
});
