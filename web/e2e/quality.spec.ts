import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { chooseTheTestExpiry } from "./desk";
import { deskView, signInAsTrader, viewSettled } from "./signIn";

const views = ["Poste", "Chaîne d'options", "Demandes de prix", "Positions", "Marchés", "Référentiel"];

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
  test(`every view of the ${theme} theme passes the WCAG 2.1 AA checks of axe @nightly`, async ({ page }) => {
    await page.evaluate((chosen) => window.localStorage.setItem("pricing-desk.theme", chosen), theme);
    await page.reload();
    await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
    const violations: Record<string, string[]> = {};
    for (const view of views) {
      await deskView(page, view).click();
      await viewSettled(page);
      const outcome = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
      violations[view] = outcome.violations
        .filter((violation) => violation.impact === "serious" || violation.impact === "critical")
        .map((violation) => `${violation.id} (${violation.nodes.length}): ${violation.nodes[0]?.target.join(" ")}`);
    }

    expect(violations).toEqual(Object.fromEntries(views.map((view) => [view, []])));
  });
}

test("the desk runs without any content security policy violation @nightly", async ({ page }) => {
  await chooseTheTestExpiry(page);
  for (const view of views) {
    await deskView(page, view).click();
    await viewSettled(page);
  }

  expect(
    await page.evaluate(() => (window as unknown as { securityPolicyViolations: string[] }).securityPolicyViolations),
  ).toEqual([]);
  const response = await page.request.get("/");
  expect(response.headers()["content-security-policy"]).toContain("default-src 'self'");
});
