import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import type { Meta, StoryObj } from "@storybook/react-vite";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { pricedInVolatility } from "../quotes/quoteUnits.testkit";
import { TicketPrices } from "../quotes/TicketPrices";

addCockpitViewMessages();

const meta = {
  title: "Cockpit/Ticket prices",
  component: TicketPrices,
  args: { stream: quoteStream(), now: Date.UTC(2026, 11, 3, 10), onFailure: () => {} },
} satisfies Meta<typeof TicketPrices>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Quoted: Story = {};
export const QuotedInVolatility: Story = { args: { stream: pricedInVolatility() } };
export const ThroughTheMarket: Story = { args: { stream: quoteStream({ Bid: "3625", Ask: "3640" }) } };
export const Traded: Story = {
  args: { stream: quoteStream({ Status: "Accepted", TradeSide: "Buy", TradePrice: "3615" }) },
};
