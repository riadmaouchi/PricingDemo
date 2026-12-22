import { expect, type Locator, type Page } from "@playwright/test";

export async function chooseTheChristmasExpiry(page: Page) {
  const christmas = page.getByRole("radio", { name: /25 déc\./ });
  await christmas.click();
  await expect(christmas).toHaveAttribute("aria-checked", "true");
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
}

const amountOf = (displayed: string) => Number(displayed.replace(/[\s\u00a0\u202f]/g, "").replace(",", "."));

export async function inspectTheStrikeNearestTheSpot(page: Page) {
  const spot = amountOf((await page.getByTestId("spot-price").textContent()) ?? "");
  const strikes = page.locator(".ag-cell.cell-strike").filter({ hasText: /\d/ });
  await expect(strikes.first()).toBeVisible({ timeout: 30_000 });
  const shown = (await strikes.allTextContents()).map(amountOf);
  const nearest = shown.reduce((best, strike) => (Math.abs(strike - spot) < Math.abs(best - spot) ? strike : best));
  await strikes.nth(shown.indexOf(nearest)).click();
}

export async function holdToTrade(button: Locator) {
  await button.click({ delay: 700 });
}

export async function buyAtTheAsk(ticket: Locator) {
  for (let attempt = 1; attempt <= 3; attempt++) {
    const buy = ticket.getByRole("button", { name: /^Acheter / });
    await expect(buy).toBeEnabled();
    await holdToTrade(buy);
    const outcome = ticket.getByRole("status").or(ticket.getByRole("alert"));
    await expect(outcome).toBeVisible({ timeout: 10_000 });
    if ((await ticket.getByRole("status").count()) > 0) {
      return;
    }
  }
}

export async function blotterRowOf(page: Page, ticket: Locator): Promise<Locator> {
  const requestId = await ticket.getAttribute("data-request-id");
  expect(requestId).not.toBeNull();
  return page.getByRole("region", { name: "Demandes de prix" }).locator(`tr[data-request-id="${requestId}"]`);
}

export async function showTheSettledRequests(page: Page) {
  const toggle = page
    .getByRole("region", { name: "Demandes de prix" })
    .getByRole("button", { name: /^Réglées aujourd'hui/ });
  await expect(toggle).toBeVisible();
  if ((await toggle.getAttribute("aria-expanded")) === "false") {
    await toggle.click();
  }
}

export async function requestDetailOf(row: Locator): Promise<Locator> {
  await row.getByRole("button").first().click();
  return row.page().getByRole("complementary", { name: "Détail de la demande" });
}
