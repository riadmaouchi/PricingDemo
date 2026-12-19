import { expect, test } from "@playwright/test";
import { developmentAccount, signInAsTrader, signInOnKeycloak } from "./signIn";

const clientSite = process.env.CLIENT_SITE_URL ?? "https://localhost:5174";

test("a cockpit session never applies on the client site, which serves no cockpit route", async ({ page }) => {
  await signInAsTrader(page);

  await page.goto(`${clientSite}/client.html`);

  await expect(page.getByRole("link", { name: "Se connecter" })).toBeVisible();
  for (const cockpitRoute of ["/bff/pricing-sheets", "/mcp"]) {
    expect((await page.request.get(`${clientSite}${cockpitRoute}`)).status(), cockpitRoute).toBe(404);
  }
  await page.goto("/");
  await expect(page.getByRole("radio", { name: "Demandes de prix" })).toBeVisible();
});

test("a client signs in on the client site with its own client and gets the client app", async ({ page }) => {
  const { username, password } = developmentAccount("client");
  await page.goto(`${clientSite}/client.html`);
  await page.getByRole("link", { name: "Se connecter" }).click();
  await signInOnKeycloak(page, username, password);

  const navigation = page.getByRole("navigation", { name: "Navigation" });
  await expect(navigation.getByRole("button", { name: "Marchés" })).toBeVisible({ timeout: 30_000 });
  await expect(page.getByRole("radiogroup", { name: "Vue" })).toHaveCount(0);
  expect((await page.request.get(`${clientSite}/api/positions/`)).status()).not.toBe(200);
});
