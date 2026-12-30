import { applyTraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { render, screen } from "@testing-library/react";

const expiries = ["2027-01-29", "2027-02-26", "2027-03-26"];
const strikes = [40_000, 44_000, 48_000, 52_000, 60_000];
const contracts = [-90, 35, -120, 50, -15];

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => {
  const boards = new Map<string, unknown>();
  return {
    useOptionChainStream: ({ expiryDate }: { expiryDate: string }) => {
      if (!boards.has(expiryDate)) {
        const application = applyTraderBoardMessage(
          null,
          traderBoardMessage({
            ExpiryDate: expiryDate,
            SpotPrice: 48_600,
            Forward: 48_800,
            Composition: {
              OptionIds: strikes.map((strike) => `${expiryDate}-${strike}`),
              IsCall: strikes.map(() => true),
              Strikes: strikes,
            },
            values: {
              Delta: strikes.map(() => 0.5),
              Gamma: strikes.map(() => 0.00004),
              Vega: strikes.map(() => 5_400),
              Theta: strikes.map(() => -18_000),
              ModelVolatility: strikes.map(() => 0.56),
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
        right: "Call",
        netQuantity: contracts[index],
        averageOpenPrice: 1_000,
        realizedProfitAndLoss: 0,
        tradeCount: 1,
        lastTradedAt: null,
      })),
    ),
  }),
}));

const { BookGreeks } = await import("../apps/cockpit/src/positions/BookGreeks");

it.each([757, 460])("shows every figure of the greeks of the book whole in %i px", async (width) => {
  render(
    <div style={{ width, padding: 12 }}>
      <BookGreeks underlyingSymbol="BTC" deltaLimit={5_000_000} />
    </div>,
  );

  const map = await screen.findByRole("table");
  const scrolled = map.parentElement as HTMLElement;
  expect(scrolled.scrollWidth).toBeLessThanOrEqual(scrolled.clientWidth);
  const levels = [...document.querySelectorAll<HTMLElement>(".book-greeks-levels li")];
  expect(levels).toHaveLength(9);
  for (const level of levels) {
    expect(level.scrollWidth).toBeLessThanOrEqual(level.clientWidth + 1);
  }
  for (const radio of screen.getAllByRole("radio")) {
    expect(radio.scrollWidth).toBeLessThanOrEqual(radio.clientWidth);
  }
});
