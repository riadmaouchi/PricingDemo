import { expect, type Page, test } from "@playwright/test";

export function developmentAccount(username: string): { username: string; password: string } {
  return { username, password: username };
}

export function traderOf(projectName: string): { username: string; password: string } {
  if (process.env.TRADER) {
    return { username: process.env.TRADER, password: process.env.TRADER_PASSWORD ?? process.env.TRADER };
  }
  return developmentAccount(projectName === "webkit" ? "trader-webkit" : "trader");
}

export async function signInAsDevelopmentAccount(page: Page, username: string) {
  const account = developmentAccount(username);
  await signInAs(page, account.username, account.password);
}

export async function signInAsTrader(page: Page) {
  const { username, password } = traderOf(test.info().project.name);
  await signInAs(page, username, password);
}

export async function signInAs(page: Page, username: string, password: string) {
  await page.addInitScript(() => {
    if (!window.sessionStorage.getItem("desk-e2e-initialized")) {
      window.localStorage.setItem("pricing-desk.language", "fr");
      window.sessionStorage.setItem("desk-e2e-initialized", "yes");
    }
  });
  await page.goto("/");
  await page.getByRole("link", { name: "Se connecter" }).click();
  await page.locator("#username").fill(username);
  await page.locator("#password").fill(password);
  await page.locator("#kc-login").click();
  if (
    await page
      .locator("#password-new")
      .isVisible({ timeout: 2_000 })
      .catch(() => false)
  ) {
    await page.locator("#password-new").fill(password);
    await page.locator("#password-confirm").fill(password);
    await page.locator("[type=submit]").click();
  }
  await expect(page.getByRole("combobox", { name: "Changer de sous-jacent" })).toBeVisible({ timeout: 30_000 });
}
