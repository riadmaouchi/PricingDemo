import { expect, type Page, test } from "@playwright/test";
import { chooseTheTestExpiry } from "./desk";
import { deskView, signInAsTrader, viewSettled } from "./signIn";

const themes = ["terminal", "night", "day"] as const;
const views = [
  { name: "Chaîne d'options", file: "chain" },
  { name: "Demandes de prix", file: "requests" },
  { name: "Positions", file: "positions" },
  { name: "Marchés", file: "markets" },
  { name: "Référentiel", file: "referential" },
];

function volatileRegions(page: Page) {
  return [
    page.locator(".favourite-tabs"),
    page.locator(".expiry-strip"),
    page.locator(".ticker"),
    page.locator(".smile-chart"),
    page.locator(".ag-grid-scrollable-area"),
    page.locator(".board-side"),
    page.locator("tbody:not(.quote-blotter-body *, .desk-positions *)"),
    page.locator(".desk-positions table"),
    page.locator(".quote-blotter-body"),
    page.locator(".status-bar"),
    page.locator(".request-detail"),
    page.locator(".desk-positions-header"),
    page.locator(".desk-greeks"),
    page.locator(".value-at-risk-figures"),
    page.locator(".panel-hint"),
    page.locator("[role='status']"),
  ];
}

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 1600, height: 900 });
  await signInAsTrader(page);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
});

for (const theme of themes) {
  test(`every view of the ${theme} theme looks as recorded`, { tag: "@workstation" }, async ({ page }) => {
    await page.evaluate((chosen) => window.localStorage.setItem("pricing-desk.theme", chosen), theme);
    await page.reload();
    await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
    await chooseTheTestExpiry(page);
    for (const view of views) {
      await deskView(page, view.name).click();
      await viewSettled(page);
      await expect(page).toHaveScreenshot(`${view.file}-${theme}.png`, {
        mask: volatileRegions(page),
        animations: "disabled",
        caret: "hide",
        maxDiffPixelRatio: 0.01,
        stylePath: "e2e/visual.css",
      });
    }
  });
}
