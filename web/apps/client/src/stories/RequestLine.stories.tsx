import type { Meta, StoryObj } from "@storybook/react-vite";
import type { OwnRequest } from "../client/OwnTrades";
import { RequestLine } from "../client/RequestLine";
import { addClientMessages } from "../i18n/clientMessages";
import { addPortfolioMessages } from "../i18n/portfolioMessages";

addClientMessages();
addPortfolioMessages();

const traded: OwnRequest = {
  requestId: "request-1",
  strategyName: "Option",
  underlyingSymbol: "BTC",
  legs: [
    {
      optionId: "call-60000",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 60_000,
      right: "Call",
      ratio: 1,
      direction: "Buy",
    },
  ],
  quantity: 2,
  requestedAt: "2026-12-03T08:58:00Z",
  settledAt: "2026-12-03T09:00:00Z",
  outcome: "Traded",
  tradeId: "trade-1",
  tradeSide: "Buy",
  tradePrice: 3_615,
  rejectionReason: null,
};

const meta = {
  title: "Client/Request line",
  component: RequestLine,
  args: { request: traded, now: Date.UTC(2026, 11, 3, 10) },
  decorators: [
    (Story) => (
      <ul>
        <Story />
      </ul>
    ),
  ],
} satisfies Meta<typeof RequestLine>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Traded: Story = {};
export const Declined: Story = {
  args: {
    request: {
      ...traded,
      outcome: "Rejected",
      tradeId: null,
      tradeSide: null,
      tradePrice: null,
      rejectionReason: "Taille trop grande",
    },
  },
};
