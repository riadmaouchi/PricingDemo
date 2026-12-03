import { expect, test } from "@playwright/test";
import { chooseTheChristmasExpiry } from "./desk";
import { signInAsTrader } from "./signIn";

const views = ["Chaîne d'options", "Demandes de prix", "Positions", "Marchés", "Référentiel"];

test("the desk requires Trusted Types and never writes markup from a string", async ({ page }) => {
  const served = await page.request.get("/");
  expect(served.headers()["content-security-policy"]).toContain(
    "require-trusted-types-for 'script'; trusted-types default",
  );
  await page.addInitScript(() => {
    const violations: string[] = [];
    Object.assign(window, { trustedTypesViolations: violations });
    document.addEventListener("securitypolicyviolation", (violation) =>
      violations.push(`${violation.effectiveDirective} ${violation.sample}`),
    );
  });

  await signInAsTrader(page);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheChristmasExpiry(page);
  for (const view of views) {
    await page.getByRole("radio", { name: view }).click();
    await page.waitForLoadState("networkidle");
  }

  expect(
    await page.evaluate(() => (window as unknown as { trustedTypesViolations: string[] }).trustedTypesViolations),
  ).toEqual([]);
});
