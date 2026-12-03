import { defineConfig, devices } from "@playwright/test";

export default defineConfig({
  testDir: "./bench",
  timeout: 900_000,
  expect: { timeout: 15_000 },
  workers: 1,
  reporter: [["list"]],
  use: {
    baseURL: process.env.DESK_URL ?? "https://localhost:5173",
    ignoreHTTPSErrors: true,
    locale: "fr-FR",
    timezoneId: "UTC",
  },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"], viewport: { width: 1680, height: 1050 } } }],
});
