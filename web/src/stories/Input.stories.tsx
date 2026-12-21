import type { Meta, StoryObj } from "@storybook/react-vite";
import { Input } from "@/components/ui/input";

const meta = {
  title: "Kit/Input",
  component: Input,
  args: { "aria-label": "Quantité", defaultValue: "10" },
} satisfies Meta<typeof Input>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Filled: Story = {};
export const Invalid: Story = { args: { "aria-label": "Quantité invalide", "aria-invalid": true, defaultValue: "-1" } };
export const Disabled: Story = { args: { disabled: true } };
