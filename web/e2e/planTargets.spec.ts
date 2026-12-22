import { expect, type Page, test } from "@playwright/test";
import { blotterRowOf, chooseTheTestExpiry } from "./desk";
import { deskView, developmentAccount, signInAsTrader, signInOnKeycloak } from "./signIn";

const clientSite = process.env.CLIENT_SITE_URL ?? "https://localhost:5174";
const mostKeystrokesToPriceARequest = 3;
const mostMillisecondsToAFirstLivePrice = 3_000;

async function passEveryOpenRequest(page: Page) {
  await deskView(page, "Demandes de prix").click();
  const inbox = page.getByRole("region", { name: "Demandes de prix" });
  await expect(inbox).toBeVisible();
  const openRows = inbox.locator('tr[data-state="open"]');
  for (let remaining = await openRows.count(); remaining > 0; remaining = await openRows.count()) {
    await openRows.first().getByRole("button").first().click();
    await page
      .getByRole("button", { name: /^Passer · / })
      .first()
      .click();
    await expect(openRows).toHaveCount(remaining - 1);
  }
}

async function signInOnTheClientSite(page: Page) {
  const { username, password } = developmentAccount("client");
  await page.goto(`${clientSite}/client.html`);
  await page.getByRole("link", { name: "Se connecter" }).click();
  await signInOnKeycloak(page, username, password);
}

const pricedClientCells = (page: Page) =>
  page.locator("table.simple-chain-table .simple-chain-price").filter({ hasText: /\d/ });

test("a trader prices a request that just arrived in at most three keys, without the mouse", async ({ page }) => {
  await signInAsTrader(page);
  await passEveryOpenRequest(page);
  await deskView(page, "Chaîne d'options").click();
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/, { timeout: 20_000 });
  const request = await blotterRowOf(page, ticket);

  const keystrokes: string[] = [];
  const press = async (key: string) => {
    keystrokes.push(key);
    await page.keyboard.press(key);
  };
  await press("g");
  await press("r");
  await expect(request).toContainText("Auto ±1 t · décalage 0 t");
  await expect(request).toHaveAttribute("aria-selected", "true");
  await press("ArrowRight");

  await expect(request).toContainText("Auto ±1 t · décalage 1 t");
  expect(keystrokes.length, `keys pressed: ${keystrokes.join(" ")}`).toBeLessThanOrEqual(mostKeystrokesToPriceARequest);
});

test("a client reads a first live price within three seconds of signing in", async ({ page }) => {
  await signInOnTheClientSite(page);

  const firstPriceAt = await page.waitForFunction(
    () => {
      const priced = [...document.querySelectorAll("table.simple-chain-table .simple-chain-price")].some((cell) =>
        /\d/.test(cell.textContent ?? ""),
      );
      return priced ? performance.now() : false;
    },
    undefined,
    { timeout: 30_000 },
  );
  const millisecondsSinceTheSignedInPageOpened = (await firstPriceAt.jsonValue()) as number;

  test.info().annotations.push({
    type: "first live price",
    description: `${Math.round(millisecondsSinceTheSignedInPageOpened)} ms after the signed-in page opened`,
  });
  expect(millisecondsSinceTheSignedInPageOpened).toBeLessThan(mostMillisecondsToAFirstLivePrice);
});

test("a client never lands on a chain without prices: the first chain shown prices the strikes around the money", {
  tag: "@smoke",
}, async ({ page }) => {
  await signInOnTheClientSite(page);

  const chain = page.locator("table.simple-chain-table");
  await expect(pricedClientCells(page).first()).toBeVisible({ timeout: 30_000 });
  const moneyLine = chain.locator("tr.simple-chain-money-line");
  await expect(moneyLine).toBeVisible();
  for (const strikeAroundTheMoney of [
    moneyLine.locator("xpath=preceding-sibling::tr[1]"),
    moneyLine.locator("xpath=following-sibling::tr[1]"),
  ]) {
    await expect(strikeAroundTheMoney.locator(".simple-chain-price").filter({ hasText: /\d/ })).not.toHaveCount(0);
  }
  const rows = chain.locator("tbody tr:not(.simple-chain-money-line)");
  const pricedRows = rows.filter({ has: page.locator(".simple-chain-price").filter({ hasText: /\d/ }) });
  expect(await pricedRows.count()).toBeGreaterThan((await rows.count()) / 2);
});
