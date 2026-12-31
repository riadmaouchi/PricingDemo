import type { Meta, StoryObj } from "@storybook/react-vite";
import { PositionCard } from "../client/PositionCard";
import type { MarkedLine } from "../client/portfolioMarks";
import { addClientMessages } from "../i18n/clientMessages";

addClientMessages();

const boughtCall: MarkedLine = {
  optionId: "call-60000",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
  netContracts: 2,
  isExpired: false,
  mark: 3_601.3,
  markSource: "market",
  value: 7_202.6,
  delta: 1.1,
  gamma: null,
  thetaPerDay: null,
  spot: 60_100,
  vegaPerVolatilityPoint: null,
};

const meta = {
  title: "Client/Position card",
  component: PositionCard,
  args: { line: boughtCall, now: Date.UTC(2026, 11, 3, 10) },
  decorators: [
    (Story) => (
      <ul className="position-cards">
        <Story />
      </ul>
    ),
  ],
} satisfies Meta<typeof PositionCard>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Bought: Story = { args: { onClose: () => {}, onRoll: () => {} } };
export const SoldAtItsTheoreticalValue: Story = {
  args: {
    line: { ...boughtCall, right: "Put", netContracts: -2, markSource: "theoretical", value: -7_202.6, delta: 0.9 },
  },
};
export const Expired: Story = {
  args: {
    line: { ...boughtCall, isExpired: true, mark: null, value: null, delta: null },
  },
};
