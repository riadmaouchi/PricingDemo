import type { Meta, StoryObj } from "@storybook/react-vite";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";

function SegmentedControl({ value }: Readonly<{ value: "call" | "both" | "put" }>) {
  return (
    <ToggleGroup type="single" defaultValue={value} aria-label="Côtés">
      <ToggleGroupItem value="call">Calls</ToggleGroupItem>
      <ToggleGroupItem value="both">Les deux</ToggleGroupItem>
      <ToggleGroupItem value="put">Puts</ToggleGroupItem>
    </ToggleGroup>
  );
}

const meta = {
  title: "Kit/Segmented control",
  component: SegmentedControl,
  args: { value: "both" },
} satisfies Meta<typeof SegmentedControl>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Both: Story = {};
export const CallsOnly: Story = { args: { value: "call" } };
