import { expect, type Locator, type Page } from "@playwright/test";
import type { TradedOption } from "./clientDesk";
import { deskView } from "./signIn";

export const testExpiryDaysAhead = 3;
const millisecondsToTradeAMovingPrice = 45_000;

export async function chooseTheTestExpiry(page: Page): Promise<string> {
  const expiries = page.getByRole("navigation", { name: "Échéances" }).getByRole("radio");
  await expect(expiries.first()).toBeVisible({ timeout: 30_000 });
  const daysAhead = (await expiries.allTextContents()).map((text) => Number(/J-(\d+)/.exec(text)?.[1] ?? -1));
  const index = daysAhead.findIndex((days) => days >= testExpiryDaysAhead);
  expect(
    index,
    `an expiry at least ${testExpiryDaysAhead} days ahead among ${daysAhead.join(", ")}`,
  ).toBeGreaterThanOrEqual(0);
  const expiry = expiries.nth(index);
  const name = (await expiry.getAttribute("aria-label")) ?? "";
  await expiry.click();
  await expect(expiry).toHaveAttribute("aria-checked", "true");
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  return name;
}

export const amountOf = (displayed: string) =>
  Number(displayed.replace(/\s/g, "").replace("\u2212", "-").replace(",", "."));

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
  await holdUntilAnswered(ticket, /^(Acheter|Buy) /);
}

export async function sellAtTheBid(ticket: Locator) {
  await holdUntilAnswered(ticket, /^(Vendre|Sell) /);
}

async function holdUntilAnswered(ticket: Locator, side: RegExp) {
  const receipt = ticket.getByRole("status");
  const tryAgain = ticket.getByRole("alert").filter({ hasText: /(réessayez|try again)$/ });
  const price = ticket.getByRole("button", { name: side });
  await expect(async () => {
    if ((await receipt.count()) === 0) {
      await expect(price).toBeEnabled({ timeout: 5_000 });
      await holdToTrade(price);
      await expect(receipt.or(ticket.getByRole("alert"))).toBeVisible({ timeout: 10_000 });
    }
    await expect(tryAgain, "the market moved under the client, who tries again").toHaveCount(0, { timeout: 1 });
  }).toPass({ timeout: millisecondsToTradeAMovingPrice });
  await expect(receipt).toBeVisible();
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

export async function dollarDeltaHeld(trader: Page, underlying: string): Promise<number> {
  const riskStrip = trader.getByRole("region", { name: "Risque du desk" });
  await expect(riskStrip).toBeVisible();
  const delta = riskStrip
    .getByRole("listitem")
    .filter({ hasText: `Delta ${underlying}` })
    .locator("data");
  return (await delta.count()) === 0 ? 0 : Number(await delta.getAttribute("value"));
}

export async function contractsHeld(trader: Page, option: TradedOption): Promise<number> {
  const row = trader
    .getByRole("region", { name: "Positions du desk" })
    .getByRole("row")
    .filter({ has: trader.getByRole("cell", { name: option.positionName, exact: true }) });
  return (await row.count()) === 0 ? 0 : amountOf((await row.first().getByRole("cell").nth(1).textContent()) ?? "");
}

export async function showThePositions(trader: Page) {
  await deskView(trader, "Positions").click();
  const positions = trader.getByRole("region", { name: "Positions du desk" });
  await expect(positions).toBeVisible();
  await expect(positions.locator(".loading-state")).toHaveCount(0);
}

export async function priceOfThePurchase(ticket: Locator, quantity: number): Promise<string> {
  await buyAtTheAsk(ticket);
  const receipt = ticket.getByRole("status").getByText(/^Achat de /);
  await expect(receipt).toBeVisible();
  const [, bought, price] = /^Achat de (\S+) à (.+)$/.exec((await receipt.textContent()) ?? "") ?? [];
  expect(bought).toBe(String(quantity));
  return price ?? "";
}
