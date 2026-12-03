import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, type Page, test } from "@playwright/test";
import { chooseTheChristmasExpiry } from "../e2e/desk";
import { signInAsTrader } from "../e2e/signIn";

const builds = {
  baseline: process.env.BASELINE_BUILD ?? "dist-baseline",
  candidate: process.env.CANDIDATE_BUILD ?? "dist",
};
const contentTypes: Record<string, string> = {
  js: "text/javascript",
  css: "text/css",
  html: "text/html",
  woff2: "font/woff2",
  svg: "image/svg+xml",
};

async function serveBuild(page: Page, directory: string) {
  await page.route("**/*", async (route) => {
    const url = new URL(route.request().url());
    const isDocument = route.request().resourceType() === "document" && url.pathname === "/";
    if (!isDocument && !url.pathname.startsWith("/assets/")) return route.fallback();
    const file = isDocument ? "index.html" : url.pathname.slice(1);
    try {
      await route.fulfill({
        body: readFileSync(join(directory, file)),
        contentType: contentTypes[file.split(".").pop() ?? ""] ?? "application/octet-stream",
      });
    } catch {
      await route.fallback();
    }
  });
}

test.use({
  launchOptions: { args: ["--disable-features=LocalNetworkAccessChecks,LocalNetworkAccessChecksWebSockets"] },
});

test("A/B rendering of two desk builds", async ({ browser }) => {
  test.setTimeout(900_000);
  const context = await browser.newContext({ viewport: { width: 1680, height: 1050 }, ignoreHTTPSErrors: true });
  const signIn = await context.newPage();
  await signInAsTrader(signIn);
  await expect(signIn.getByTestId("spot-price")).toHaveText(/\d/);
  await signIn.close();
  const results: Record<string, number[][]> = { baseline: [], candidate: [] };
  for (let round = 0; round < 4; round++) {
    for (const variant of ["baseline", "candidate"] as const) {
      const page = await context.newPage();
      await serveBuild(page, builds[variant]);
      await page.goto("/");
      await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
      await chooseTheChristmasExpiry(page);
      await page.waitForTimeout(4_000);
      const session = await context.newCDPSession(page);
      await session.send("Performance.enable");
      const metric = async (name: string) =>
        ((await session.send("Performance.getMetrics")).metrics as { name: string; value: number }[]).find(
          (each) => each.name === name,
        )?.value ?? 0;
      const before = [await metric("TaskDuration"), await metric("ScriptDuration")];
      await page.waitForTimeout(10_000);
      const sample = [
        Math.round(((await metric("TaskDuration")) - before[0]) * 1000),
        Math.round(((await metric("ScriptDuration")) - before[1]) * 1000),
      ];
      results[variant].push(sample);
      process.stdout.write(`AB round ${round} ${variant} tasks ${sample[0]} ms scripts ${sample[1]} ms\n`);
      await page.close();
    }
  }
  const median = (values: number[]) => [...values].sort((a, b) => a - b)[Math.floor(values.length / 2)] ?? 0;
  for (const variant of ["baseline", "candidate"]) {
    process.stdout.write(
      `AB median ${variant} tasks ${median(results[variant].map((each) => each[0]))} ms scripts ${median(results[variant].map((each) => each[1]))} ms\n`,
    );
  }
});
