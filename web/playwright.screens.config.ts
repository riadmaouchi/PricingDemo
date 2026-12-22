import { defineConfig, devices } from "@playwright/test";

export default defineConfig({
  testDir: "site-screens",
  timeout: 180_000,
  expect: { timeout: 30_000 },
  workers: 1,
  reporter: "list",
  use: {
    ...devices["Desktop Chrome"],
    baseURL: process.env.DESK_URL ?? "https://localhost:5173",
    ignoreHTTPSErrors: true,
    locale: "en-GB",
    timezoneId: "UTC",
    viewport: { width: 1600, height: 900 },
  },
});
