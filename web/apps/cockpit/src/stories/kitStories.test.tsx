import { composeStories } from "@storybook/react";
import { render } from "@testing-library/react";
import axe from "axe-core";
import type { ReactNode } from "react";
import * as badges from "./Badge.stories";
import * as buttons from "./Button.stories";
import { deskStoriesPreview, storyThemes } from "./deskStoriesPreview";
import * as inputs from "./Input.stories";
import * as limits from "./LimitUsages.stories";
import * as scales from "./PriceScale.stories";
import * as segmented from "./SegmentedControl.stories";
import * as states from "./States.stories";
import * as prices from "./TicketPrices.stories";

const kit = {
  Button: buttons,
  Badge: badges,
  Input: inputs,
  Segmented: segmented,
  States: states,
  "Limit usages": limits,
  "Price scale": scales,
  "Ticket prices": prices,
};

type ComposedStory = (props: Record<string, never>) => ReactNode;

function storiesIn(theme: (typeof storyThemes)[number]): [string, ComposedStory][] {
  const annotations = { ...deskStoriesPreview, initialGlobals: { theme } };
  return Object.entries(kit).flatMap(([component, stories]) =>
    Object.entries<ComposedStory>(composeStories(stories, annotations)).map(
      ([name, Story]): [string, ComposedStory] => [`${component}/${name}`, Story],
    ),
  );
}

describe("stories of the cockpit", () => {
  it("draws every state of every component that has a story", () => {
    const names = storiesIn("terminal").map(([name]) => name);

    expect(names).toEqual(
      expect.arrayContaining([
        "Button/Disabled",
        "Input/Invalid",
        "States/Unavailable",
        "States/Loading",
        "Limit usages/CloseAndBeyond",
        "Ticket prices/Quoted",
      ]),
    );
    expect(names.length).toBeGreaterThanOrEqual(28);
  });

  it.each(storyThemes)(
    "leaves no accessibility violation axe can find without a layout, in the %s theme",
    async (theme) => {
      const violations: string[] = [];
      for (const [name, Story] of storiesIn(theme)) {
        const { container, unmount } = render(<Story />);
        const outcome = await axe.run(container, { rules: { "color-contrast": { enabled: false } } });
        violations.push(...outcome.violations.map((violation) => `${name}: ${violation.id}`));
        unmount();
      }

      expect(violations).toEqual([]);
      expect(document.documentElement.dataset.theme).toBe(theme);
    },
  );
});
