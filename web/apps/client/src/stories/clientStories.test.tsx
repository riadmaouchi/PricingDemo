import { composeStories } from "@storybook/react";
import { render } from "@testing-library/react";
import axe from "axe-core";
import type { ReactNode } from "react";
import * as horizons from "./HorizonChart.stories";
import * as positions from "./PositionCard.stories";
import * as requests from "./RequestLine.stories";

type ComposedStory = (props: Record<string, never>) => ReactNode;

const stories = [horizons, positions, requests].flatMap((module) =>
  Object.entries<ComposedStory>(composeStories(module)),
);

describe("stories of the client site", () => {
  it.each(stories)("draws %s without a missing text nor an accessibility violation", async (_, Story) => {
    const { container } = render(<Story />);

    const outcome = await axe.run(container, { rules: { "color-contrast": { enabled: false } } });

    expect(outcome.violations.map((violation) => violation.id)).toEqual([]);
    expect(container.textContent).not.toBe("");
    expect(container.textContent).not.toMatch(/client\.|simpleTrade\.|trades\./);
  });
});
