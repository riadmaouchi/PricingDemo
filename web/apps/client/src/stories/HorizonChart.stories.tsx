import type { Meta, StoryObj } from "@storybook/react-vite";
import { HorizonChart } from "../client/HorizonChart";
import { priceScaleOf } from "../client/horizon";

const market = { spot: 60_100, forward: 60_200, yearsToExpiry: 22 / 365, smile: [{ strike: 60_000, volatility: 0.5 }] };
const history = [58_400, 58_900, 58_700, 59_500, 59_200, 59_900, 60_400, 60_000];

const meta = {
  title: "Client/Horizon chart",
  component: HorizonChart,
  args: { market, history, scale: priceScaleOf(market, history), gain: undefined, expiry: "25 déc. 2026" },
} satisfies Meta<typeof HorizonChart>;

export default meta;

type Story = StoryObj<typeof meta>;

export const WithoutATarget: Story = {};
export const AimingHigher: Story = {
  args: {
    targets: [66_000],
    onTarget: () => {},
    gain: { legs: [{ strike: 62_000, right: "Call", ratio: 1, direction: "Buy" }], premium: 1_800 },
  },
};
