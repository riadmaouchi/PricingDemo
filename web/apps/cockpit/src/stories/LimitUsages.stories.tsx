import type { Meta, StoryObj } from "@storybook/react-vite";
import { LimitUsages } from "../quotes/LimitUsages";
import { deskBeyondItsLimits, deskWithinItsLimits } from "./deskOfTheStories.testkit";

const meta = {
  title: "Cockpit/Limit usages",
  component: LimitUsages,
  args: { desk: deskWithinItsLimits },
} satisfies Meta<typeof LimitUsages>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Comfortable: Story = {};
export const CloseAndBeyond: Story = { args: { desk: deskBeyondItsLimits } };
export const Short: Story = { args: { desk: deskBeyondItsLimits, isShort: true } };
