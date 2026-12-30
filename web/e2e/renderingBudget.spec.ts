import { expect, test } from "@playwright/test";
import { chooseTheTestExpiry } from "./desk";
import renderBudget from "./render-budget.json" with { type: "json" };
import { signInAsTrader } from "./signIn";

test.use({ trace: "off" });

test("the streaming chain view stays within its rendering budget @nightly", async ({ page, browserName }, testInfo) => {
  test.skip(browserName !== "chromium", "rendering metrics come from the Chrome DevTools Protocol");
  test.setTimeout(90_000);
  await page.setViewportSize({ width: 1680, height: 1050 });
  await signInAsTrader(page);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheTestExpiry(page);
  await page.waitForTimeout(4_000);
  const session = await page.context().newCDPSession(page);
  await session.send("Performance.enable");
  const metric = async (name: string) =>
    ((await session.send("Performance.getMetrics")).metrics as { name: string; value: number }[]).find(
      (each) => each.name === name,
    )?.value ?? 0;
  const windows: { tasks: number; scripts: number }[] = [];
  for (let window = 0; window < 3; window++) {
    const tasks = await metric("TaskDuration");
    const scripts = await metric("ScriptDuration");
    await page.waitForTimeout(10_000);
    windows.push({
      tasks: ((await metric("TaskDuration")) - tasks) * 1000,
      scripts: ((await metric("ScriptDuration")) - scripts) * 1000,
    });
  }
  const median = (values: number[]) => [...values].sort((left, right) => left - right)[1] ?? 0;
  const measured = {
    tasks: median(windows.map((each) => each.tasks)),
    scripts: median(windows.map((each) => each.scripts)),
  };
  testInfo.annotations.push({ type: "render", description: JSON.stringify(measured) });

  expect(measured.tasks).toBeLessThan(renderBudget.chainViewTaskMillisecondsPerTenSeconds);
  expect(measured.scripts).toBeLessThan(renderBudget.chainViewScriptMillisecondsPerTenSeconds);
});
