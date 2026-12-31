import { expect, type Page, type TestInfo, test } from "@playwright/test";
import { deskView, signInAsDevelopmentAccount, signInAsTrader } from "./signIn";

const underlyingOfEachBrowser: Record<string, string> = { chromium: "ETH", webkit: "SOL" };

function underlyingOf(testInfo: TestInfo): string {
  return underlyingOfEachBrowser[testInfo.project.name] ?? "ETH";
}

async function openTheChainParameters(page: Page, underlying: string) {
  await page.getByRole("combobox", { name: "Changer de sous-jacent" }).click();
  await page.getByRole("combobox", { name: "Sous-jacent", exact: true }).fill(underlying);
  await expect(page.getByRole("listbox").getByRole("option", { name: underlying, exact: true })).toBeVisible();
  await page.getByRole("listbox").getByRole("option", { name: underlying, exact: true }).click();
  await expect(page.locator(".ticker-symbol")).toHaveText(underlying);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await page.getByRole("button", { name: /^Paramètres v\d+$/ }).click();
  return page.getByRole("region", { name: "Paramètres de pricing" });
}

test(
  "a trader forces the volatility over the market smile, sees it used and the history records who did it",
  { tag: "@nightly" },
  async ({ page }, testInfo) => {
    await signInAsTrader(page);
    const panel = await openTheChainParameters(page, underlyingOf(testInfo));
    await expect(panel.getByTestId("pricing-inputs")).toBeVisible();
    await expect(panel.getByTestId("pricing-parameters-current")).toContainText(/Paramètres du desk v\d+/);

    const form = panel.getByRole("form", { name: "Modifier les paramètres" });
    const force = form.getByRole("checkbox", { name: "Forcer la volatilité (ignorer le smile)" });
    await force.check();
    await form.getByRole("button", { name: "Appliquer" }).click();

    await expect(panel.getByTestId("volatility-source")).toHaveText("forcé par le desk", { timeout: 20_000 });
    await expect(panel.getByTestId("pricing-parameters-current")).toContainText("Forcé");
    await expect(panel.getByRole("listitem").first()).toContainText("trader");

    await expect(force).toBeChecked();
    await force.uncheck();
    await form.getByRole("button", { name: "Appliquer" }).click();
    await expect(panel.getByTestId("volatility-source")).not.toHaveText("forcé par le desk", { timeout: 20_000 });
  },
);

test(
  "a client reads the pricing parameters but the gateway refuses any change from it",
  { tag: "@nightly" },
  async ({ page }, testInfo) => {
    await signInAsDevelopmentAccount(page, "client");
    const underlying = underlyingOf(testInfo);
    const panel = await openTheChainParameters(page, underlying);
    await expect(panel.getByTestId("pricing-parameters-current")).toBeVisible();
    await expect(panel.getByRole("form", { name: "Modifier les paramètres" })).toHaveCount(0);

    const status = await page.evaluate(async (symbol) => {
      const response = await fetch(`/api/pricing-parameters/underlying-pricing-parameters/${symbol}`, {
        method: "PUT",
        headers: { "X-CSRF": "1", "Content-Type": "application/json" },
        credentials: "same-origin",
        body: JSON.stringify({ volatility: 0.5, riskFreeRate: 0.04, dividendYield: 0, expectedVersion: 1 }),
      });
      return response.status;
    }, underlying);
    expect(status).toBe(403);
  },
);

test(
  "a trader marks the volatility of an expiry above the market, the history records it, then goes back to the market",
  { tag: "@nightly" },
  async ({ page }, testInfo) => {
    await signInAsTrader(page);
    const panel = await openTheChainParameters(page, underlyingOf(testInfo));
    const marks = panel.getByRole("region", { name: "Marks du desk" });
    const form = marks.getByRole("form", { name: "Modifier les marks du desk" });
    await expect(marks).toContainText(/Marks du desk · v\d+/);
    const versionBefore = Number((await marks.getByRole("heading").textContent())?.match(/v(\d+)/)?.[1] ?? 0);

    await form.getByLabel("Vol ATM (pts)").fill("3");
    await form.getByLabel("Skew (pts / 10 %)").fill("-1");
    await form.getByLabel(/^Motif/).fill("e2e view above the market");
    await form.getByRole("button", { name: "Appliquer" }).click();

    await expect(marks.getByRole("heading")).toHaveText(`Marks du desk · v${versionBefore + 1}`, { timeout: 20_000 });
    await expect(marks.getByRole("list", { name: "Historique des marks" }).getByRole("listitem").first()).toContainText(
      /trader.*ATM \+3,0 pt · skew -1,0 pt/,
    );

    await marks.getByRole("button", { name: "Revenir au marché" }).click();
    await expect(marks.getByRole("heading")).toHaveText(`Marks du desk · v${versionBefore + 2}`, { timeout: 20_000 });
    await expect(form.getByLabel("Vol ATM (pts)")).toHaveValue("0");
  },
);

test(
  "a trader reads every underlying in the parameters view and brings a forced one back to the market",
  { tag: "@nightly" },
  async ({ page }, testInfo) => {
    const underlying = underlyingOf(testInfo);
    await signInAsTrader(page);
    const panel = await openTheChainParameters(page, underlying);
    const form = panel.getByRole("form", { name: "Modifier les paramètres" });
    await form.getByRole("checkbox", { name: "Forcer la volatilité (ignorer le smile)" }).check();
    await form.getByRole("button", { name: "Appliquer" }).click();
    await expect(panel.getByTestId("pricing-parameters-current")).toContainText("Forcé");
    await page.keyboard.press("Escape");

    await deskView(page, "Paramètres et marks").click();
    const view = page.getByRole("region", { name: "Paramètres et marks du desk" });
    const row = view.getByRole("row").filter({ has: page.getByRole("button", { name: underlying, exact: true }) });
    await expect(row.getByText("Vol forcée")).toBeVisible();

    await view.getByLabel(/Motif des retours au marché/).fill("e2e back to the market");
    await row.getByRole("button", { name: "Revenir au marché" }).click();

    await expect(row.getByText("Marché", { exact: true })).toBeVisible();
    await expect(row.getByRole("button", { name: "Revenir au marché" })).toHaveCount(0);
  },
);
