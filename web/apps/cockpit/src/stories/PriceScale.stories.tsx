import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import type { Meta, StoryObj } from "@storybook/react-vite";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { PriceScale } from "../quotes/PriceScale";

addCockpitViewMessages();

const meta = {
  title: "Cockpit/Price scale",
  component: PriceScale,
  args: { stream: quoteStream() },
} satisfies Meta<typeof PriceScale>;

export default meta;

type Story = StoryObj<typeof meta>;

export const ReadOnly: Story = {};
export const Movable: Story = { args: { onPriceManually: async () => {} } };
