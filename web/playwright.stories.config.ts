import { defineConfig, devices } from "@playwright/test";

const storiesPort = 6007;

export default defineConfig({
  testDir: "stories-visual",
  snapshotPathTemplate: "{testDir}/references/{arg}{ext}",
  fullyParallel: true,
  reporter: "list",
  expect: { toHaveScreenshot: { animations: "disabled", caret: "hide", maxDiffPixelRatio: 0.001 } },
  use: {
    ...devices["Desktop Chrome"],
    baseURL: `http://localhost:${storiesPort}`,
    viewport: { width: 800, height: 400 },
  },
  webServer: {
    command: `node stories-visual/serveStorybook.ts storybook-static ${storiesPort}`,
    url: `http://localhost:${storiesPort}/index.json`,
    reuseExistingServer: false,
  },
});
