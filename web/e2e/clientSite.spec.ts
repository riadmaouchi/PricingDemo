import AxeBuilder from "@axe-core/playwright";
import { expect, test } from "@playwright/test";
import { deskView, developmentAccount, signInAsTrader, signInOnKeycloak } from "./signIn";

const clientSite = process.env.CLIENT_SITE_URL ?? "https://localhost:5174";

test("a cockpit session never applies on the client site, which serves no cockpit route", async ({ page }) => {
  await signInAsTrader(page);

  await page.goto(`${clientSite}/client.html`);

  await expect(page.getByRole("link", { name: "Se connecter" })).toBeVisible();
  const pricingSheets = await page.request.get(`${clientSite}/bff/pricing-sheets`, { headers: { "X-CSRF": "1" } });
  expect(pricingSheets.status()).toBe(404);
  const modelContext = await page.request.post(`${clientSite}/mcp`, {
    headers: { "X-CSRF": "1", Accept: "application/json, text/event-stream" },
    data: { jsonrpc: "2.0", id: 1, method: "tools/list" },
  });
  expect(modelContext.headers()["content-type"] ?? "").not.toMatch(/json|event-stream/);
  await page.goto("/");
  await expect(deskView(page, "Demandes de prix")).toBeVisible();
});

test("a client signs in on the client site with its own client and gets the client app", { tag: "@smoke" }, async ({
  page,
}) => {
  const { username, password } = developmentAccount("client");
  await page.goto(`${clientSite}/client.html`);
  await page.getByRole("link", { name: "Se connecter" }).click();
  await signInOnKeycloak(page, username, password);

  const navigation = page.getByRole("navigation", { name: "Navigation" });
  await expect(navigation.getByRole("button", { name: "Marchés" })).toBeVisible({ timeout: 30_000 });
  await expect(page.getByRole("radiogroup", { name: "Vue" })).toHaveCount(0);
  expect((await page.request.get(`${clientSite}/api/positions/`)).status()).not.toBe(200);
});

test("a client trades from a phone: every section fits the screen and axe finds no serious violation", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  const { username, password } = developmentAccount("client");
  await page.goto(`${clientSite}/client.html`);
  await page.getByRole("link", { name: "Se connecter" }).click();
  await signInOnKeycloak(page, username, password);
  const navigation = page.getByRole("navigation", { name: "Navigation" });
  await expect(navigation.getByRole("button", { name: "Trader" })).toBeVisible({ timeout: 30_000 });

  const findings: Record<string, string[]> = {};
  for (const section of ["Trader", "Portefeuille", "Activité", "Marchés"]) {
    await navigation.getByRole("button", { name: section }).click();
    await page.waitForLoadState("networkidle");
    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    const outcome = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    findings[section] = [
      ...(overflow > 0 ? [`scrolls sideways by ${overflow} px`] : []),
      ...outcome.violations
        .filter((violation) => violation.impact === "serious" || violation.impact === "critical")
        .map((violation) => `${violation.id} (${violation.nodes.length}): ${violation.nodes[0]?.target.join(" ")}`),
    ];
  }

  expect(findings).toEqual({ Trader: [], Portefeuille: [], Activité: [], Marchés: [] });
});
