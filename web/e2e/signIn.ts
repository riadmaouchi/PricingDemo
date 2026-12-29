import { expect, type Page, test } from "@playwright/test";

export const clientSite = process.env.CLIENT_SITE_URL ?? "https://localhost:5174";

export function developmentAccount(username: string): { username: string; password: string } {
  return { username, password: username };
}

export function traderOf(projectName: string): { username: string; password: string } {
  if (process.env.TRADER) {
    return { username: process.env.TRADER, password: process.env.TRADER_PASSWORD ?? process.env.TRADER };
  }
  return developmentAccount(projectName === "webkit" ? "trader-webkit" : "trader");
}

export async function signInAsTheOtherTrader(page: Page) {
  await signInAsDevelopmentAccount(page, test.info().project.name === "webkit" ? "trader" : "trader-webkit");
}

export async function signInAsDevelopmentAccount(page: Page, username: string) {
  const account = developmentAccount(username);
  await signInAs(page, account.username, account.password);
}

export async function signInAsTrader(page: Page) {
  const { username, password } = traderOf(test.info().project.name);
  await signInAs(page, username, password);
  await quotingResumed(page);
}

export async function quotingResumed(page: Page) {
  const riskStrip = page.locator("section.risk-strip");
  await expect(riskStrip).toBeVisible({ timeout: 30_000 });
  if ((await riskStrip.getAttribute("data-halted")) === "true") {
    await riskStrip.getByRole("button", { name: /^(Reprendre la cotation|Resume quoting)$/ }).click();
    await expect(riskStrip).toHaveAttribute("data-halted", "false", { timeout: 20_000 });
  }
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
  await signInOnKeycloak(page, username, password);
  await expect(page.getByRole("combobox", { name: "Changer de sous-jacent" })).toBeVisible({ timeout: 30_000 });
  await openTheChainView(page);
}

export function deskView(page: Page, name: string) {
  return page.getByRole("radiogroup", { name: /^(Vue|View)$/ }).getByRole("radio", { name, exact: true });
}

export async function viewSettled(page: Page) {
  await page.waitForFunction(
    () =>
      document.readyState === "complete" &&
      document.querySelector(".grid-skeleton, .smile-skeleton, .loading-state") === null,
  );
  await page.evaluate(() => document.fonts.ready.then(() => undefined));
}

export async function openTheChainView(page: Page) {
  const chain = deskView(page, "Chaîne d'options");
  if ((await chain.count()) > 0) {
    await chain.click();
  }
}

export async function signInOnKeycloak(page: Page, username: string, password: string) {
  await page.locator("#username").fill(username);
  await page.locator("#password").fill(password);
  const keycloakOrigin = new URL(page.url()).origin;
  await page.locator("#kc-login").click();
  const updatesPassword = await Promise.race([
    page
      .locator("#password-new")
      .waitFor({ timeout: 30_000 })
      .then(() => true),
    page.waitForURL((url) => url.origin !== keycloakOrigin, { timeout: 30_000 }).then(() => false),
  ]);
  if (updatesPassword) {
    await page.locator("#password-new").fill(password);
    await page.locator("#password-confirm").fill(password);
    await page.locator("[type=submit]").click();
  }
}

export async function signInOnTheClientSite(page: Page) {
  const { username, password } = developmentAccount("client");
  await page.goto(`${clientSite}/`);
  await page.getByRole("link", { name: "Se connecter" }).click();
  await signInOnKeycloak(page, username, password);
}
