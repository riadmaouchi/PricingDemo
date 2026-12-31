import { expect, test } from "@playwright/test";
import { chooseTheTestExpiry } from "./desk";
import { deskView, signInAsTrader, viewSettled } from "./signIn";

const views = ["Chaîne d'options", "Demandes de prix", "Positions", "Marchés", "Référentiel"];

test("the desk requires Trusted Types and never writes markup from a string", { tag: "@nightly" }, async ({ page }) => {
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
  await chooseTheTestExpiry(page);
  for (const view of views) {
    await deskView(page, view).click();
    await viewSettled(page);
  }

  expect(
    await page.evaluate(() => (window as unknown as { trustedTypesViolations: string[] }).trustedTypesViolations),
  ).toEqual([]);
});
