import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { chooseTheChristmasExpiry } from "./desk";
import renderBudget from "./render-budget.json" with { type: "json" };
import { signInAsTrader } from "./signIn";

const views = ["Chaîne d'options", "Demandes de prix", "Positions", "Marchés", "Référentiel"];

async function recordPolicyViolations(page: Page) {
  await page.addInitScript(() => {
    const recorded: string[] = [];
    Object.assign(window, { securityPolicyViolations: recorded });
    document.addEventListener("securitypolicyviolation", (event) =>
      recorded.push(`${event.violatedDirective} ${event.blockedURI}`),
    );
  });
}

test.beforeEach(async ({ page }) => {
  await recordPolicyViolations(page);
  await signInAsTrader(page);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
});

for (const theme of ["terminal", "night", "day"] as const) {
  test(`every view of the ${theme} theme passes the WCAG 2.1 AA checks of axe`, async ({ page }) => {
    await page.evaluate((chosen) => window.localStorage.setItem("pricing-desk.theme", chosen), theme);
    await page.reload();
    await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
    const violations: Record<string, string[]> = {};
    for (const view of views) {
      await page.getByRole("radio", { name: view }).click();
      await page.waitForLoadState("networkidle");
      const outcome = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
      violations[view] = outcome.violations
        .filter((violation) => violation.impact === "serious" || violation.impact === "critical")
        .map((violation) => `${violation.id} (${violation.nodes.length}): ${violation.nodes[0]?.target.join(" ")}`);
    }

    expect(violations).toEqual(Object.fromEntries(views.map((view) => [view, []])));
  });
}

test("the desk runs without any content security policy violation", async ({ page }) => {
  await chooseTheChristmasExpiry(page);
  for (const view of views) {
    await page.getByRole("radio", { name: view }).click();
    await page.waitForLoadState("networkidle");
  }

  expect(
    await page.evaluate(() => (window as unknown as { securityPolicyViolations: string[] }).securityPolicyViolations),
  ).toEqual([]);
  const response = await page.request.get("/");
  expect(response.headers()["content-security-policy"]).toContain("default-src 'self'");
});

test("the streaming chain view stays within its rendering budget", async ({ page, browserName }, testInfo) => {
  test.skip(browserName !== "chromium", "rendering metrics come from the Chrome DevTools Protocol");
  test.setTimeout(90_000);
  await page.setViewportSize({ width: 1680, height: 1050 });
  await chooseTheChristmasExpiry(page);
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
