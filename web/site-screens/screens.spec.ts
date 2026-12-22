import { fileURLToPath } from "node:url";
import { expect, type Page, test } from "@playwright/test";
import { developmentAccount, signInAsTrader, signInOnKeycloak } from "../e2e/signIn";

const screensDirectory = new URL("../../site/src/assets/screens/", import.meta.url);
const screenFile = (name: string) => fileURLToPath(new URL(`${name}.png`, screensDirectory));
const clientSite = process.env.CLIENT_SITE_URL ?? "https://localhost:5174";
const settled = 2_500;

const cockpitViews = [
  ["chain", "Option chain"],
  ["requests", "Requests for stream"],
  ["positions", "Positions"],
  ["parameters", "Parameters and marks"],
  ["markets", "Markets"],
] as const;

async function readTheDeskIn(page: Page, theme: string) {
  await page.evaluate((chosenTheme) => {
    window.localStorage.setItem("pricing-desk.language", "en");
    window.localStorage.setItem("pricing-desk.theme", chosenTheme);
  }, theme);
  await page.reload();
}

for (const theme of ["terminal", "day"]) {
  test(`the cockpit of a trader in the ${theme} theme`, async ({ page }) => {
    await signInAsTrader(page);
    await readTheDeskIn(page, theme);
    const views = page.getByRole("radiogroup", { name: "View" });
    await expect(views).toBeVisible();
    const resume = page.getByRole("button", { name: "Resume quoting" }).first();
    const isHalted = await resume.waitFor({ timeout: 10_000 }).then(
      () => true,
      () => false,
    );
    if (isHalted) {
      await resume.click();
      await expect(page.getByRole("button", { name: "Resume quoting" })).toHaveCount(0);
    }
    for (const [file, view] of cockpitViews) {
      await views.getByRole("radio", { name: view, exact: true }).click();
      if (file === "chain") {
        await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
      }
      await page.waitForTimeout(settled);
      await page.screenshot({ path: screenFile(`cockpit-${file}-${theme}`) });
    }
  });
}

test("the client site, on a desk and on a phone", async ({ page }) => {
  const { username, password } = developmentAccount("client");
  await page.goto(`${clientSite}/client.html`);
  await page.evaluate(() => {
    window.localStorage.setItem("pricing-desk.language", "en");
    window.localStorage.setItem("pricing-desk.theme", "terminal");
  });
  await page.reload();
  await page.getByRole("link", { name: /sign in/i }).click();
  await signInOnKeycloak(page, username, password);
  const navigation = page.getByRole("navigation", { name: "Navigation" });
  await expect(navigation).toBeVisible();
  const skipTheGuide = page.getByRole("button", { name: "Skip the guide" });
  if (await skipTheGuide.isVisible()) {
    await skipTheGuide.click();
  }
  for (const section of ["Trade", "Portfolio", "Markets"]) {
    await navigation.getByRole("button", { name: section }).click();
    await page.waitForTimeout(settled);
    await page.screenshot({ path: screenFile(`client-${section.toLowerCase()}`) });
  }
  await page.setViewportSize({ width: 390, height: 844 });
  await navigation.getByRole("button", { name: "Trade" }).click();
  await page.waitForTimeout(settled);
  await page.screenshot({ path: screenFile("client-phone") });
});
