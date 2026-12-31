import { readFileSync } from "node:fs";
import { expect, test } from "@playwright/test";

type StoryIndex = { entries: Record<string, { id: string; type: string }> };

const index = JSON.parse(readFileSync(new URL("../storybook-static/index.json", import.meta.url), "utf8")) as StoryIndex;
const stories = Object.values(index.entries).filter((entry) => entry.type === "story");
const keyOfAMissingText = /\b[a-z][A-Za-z]+(\.[a-z][A-Za-z]+)+\b/;
const themes = ["terminal", "night", "day"] as const;

test("the static Storybook holds the stories of the kit and of the business components", () => {
  expect(stories.length).toBeGreaterThanOrEqual(35);
});

for (const story of stories) {
  for (const theme of themes) {
    test(`${story.id} looks as its reference in the ${theme} theme`, async ({ page }) => {
      await page.goto(`/iframe.html?id=${story.id}&globals=theme:${theme}&viewMode=story`);
      const root = page.locator("#storybook-root");
      await expect(page.locator("html")).toHaveAttribute("data-theme", theme);
      await expect(root.locator(":scope > *")).not.toHaveCount(0);
      expect(await root.innerText()).not.toMatch(keyOfAMissingText);
      await expect(root).toHaveScreenshot(`${story.id}-${theme}.png`);
    });
  }
}
