import { expect, type Locator, type Page } from "@playwright/test";
import {
  askForAPrice,
  openTheTicketOfTheCallAtTheMoney,
  openTheTicketOfThePutAtTheMoney,
  optionOf,
} from "./clientDesk";
import { amountOf, blotterRowOf, priceOfThePurchase, sellAtTheBid, showTheSettledRequests } from "./desk";
import { test } from "./people";
import { deskView } from "./signIn";

const quantity = 1;
const tokensForSeveralPremiums = "1000000";
const millisecondsToSettle = 60_000;
const deskAccount = "desk";
const putsSold = 5;
const tokensPledged = "500000";
const millisecondsToMeasureTheMargins = 150_000;

async function theLedgerOf(trader: Page): Promise<Locator> {
  await deskView(trader, "Jetons").click();
  const ledger = trader.getByRole("region", { name: "Jetons", exact: true });
  await expect(ledger.getByText("Chaque jeton a son dollar en réserve.")).toBeVisible();
  return ledger;
}

async function openTheAccountOf(ledger: Locator, clientId: string) {
  await ledger.getByLabel("Identifiant du compte").fill(clientId);
  await ledger.getByRole("button", { name: "Ouvrir", exact: true }).click();
  await expect(ledger.getByRole("form", { name: "Enregistrer un mouvement" })).toBeVisible();
}

async function recordMovement(ledger: Locator, kind: string, amount: string) {
  const form = ledger.getByRole("form", { name: "Enregistrer un mouvement" });
  await form.getByLabel("Mouvement", { exact: true }).selectOption({ label: kind });
  await form.getByLabel("Montant").fill(amount);
  await form.getByRole("button", { name: "Enregistrer" }).click();
  await expect(form.getByRole("status")).toBeVisible();
}

async function showTheTokensOf(client: Page) {
  await client.getByRole("navigation", { name: "Navigation" }).getByRole("button", { name: "Portefeuille" }).click();
  await expect(client.getByRole("region", { name: "Mon compte en jetons" })).toBeVisible();
}

async function tokensAvailableTo(client: Page): Promise<number> {
  const figure = client.locator(".own-tokens-figures > div").filter({ hasText: "Disponible" }).locator("dd");
  return amountOf((await figure.textContent()) ?? "");
}

async function issueTokens(ledger: Locator, otherLedger: Locator, clientId: string) {
  await openTheAccountOf(ledger, clientId);
  await recordMovement(ledger, "Dépôt de dollars", tokensForSeveralPremiums);
  await recordMovement(ledger, "Émission de jetons", tokensForSeveralPremiums);
  const asked = ledger
    .getByRole("region", { name: "Émissions à approuver" })
    .getByRole("row")
    .filter({ hasText: clientId });
  await expect(asked).toContainText("Attend un autre trader");
  await expect(asked.getByRole("button", { name: "Approuver" })).toHaveCount(0);

  await otherLedger
    .getByRole("region", { name: "Émissions à approuver" })
    .getByRole("row")
    .filter({ hasText: clientId })
    .getByRole("button", { name: "Approuver" })
    .click();
  await expect(asked).toHaveCount(0);
}

async function theClientBuys(client: Page, trader: Page) {
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  const { underlying } = await optionOf(ticket);
  await askForAPrice(ticket, quantity);
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  await priceOfThePurchase(ticket, quantity);
  await deskView(trader, "Demandes de prix").click();
  const request = await blotterRowOf(trader, ticket);
  await showTheSettledRequests(trader);
  await expect(request).toHaveAttribute("data-state", "settled");
  return underlying;
}

test("a premium waits for its tokens: one trader asks for the issue, another approves it, and the trade is paid", {
  tag: "@nightly",
}, async ({ trader, otherTrader, client }) => {
  test.setTimeout(240_000);
  const underlying = await theClientBuys(client, trader);
  const ledger = await theLedgerOf(trader);
  const waiting = ledger.getByRole("region", { name: "Trades en attente de paiement" });
  const owed = waiting.getByRole("row").filter({ hasText: underlying }).last();
  await expect(owed, "the client holds no token yet").toBeVisible({ timeout: millisecondsToSettle });
  const clientId = (await owed.getByTitle("Ouvrir ce compte").textContent()) ?? "";

  await issueTokens(ledger, await theLedgerOf(otherTrader), clientId);

  await expect(waiting.getByText("Aucun trade en attente")).toBeVisible({ timeout: millisecondsToSettle });
  await showTheTokensOf(client);
  await client.getByText("Règlement de mes trades").click();
  await expect(client.locator('.own-tokens [data-state="settled"]').first()).toHaveText("Réglé");
  await expect.poll(() => tokensAvailableTo(client)).toBeGreaterThan(0);
  expect(await tokensAvailableTo(client), "the premium left the account").toBeLessThan(
    Number(tokensForSeveralPremiums),
  );

  await openTheAccountOf(ledger, clientId);
  const reason = `Scenario ${Date.now()}`;
  const freeze = (of: Locator) => of.getByRole("form", { name: "Geler ou débloquer le compte" });
  await freeze(ledger).getByLabel("Raison").fill(reason);
  await freeze(ledger).getByRole("button", { name: "Geler le compte" }).click();
  try {
    await expect(ledger.getByText("Un autre trader que vous peut le débloquer.")).toBeVisible();
    await expect(client.getByText(/^Votre compte est suspendu/)).toBeVisible({ timeout: millisecondsToSettle });
  } finally {
    const otherLedger = await theLedgerOf(otherTrader);
    await openTheAccountOf(otherLedger, clientId);
    await freeze(otherLedger).getByLabel("Raison").fill(reason);
    await freeze(otherLedger).getByRole("button", { name: "Débloquer le compte" }).click();
  }
  await expect(client.getByText(/^Votre compte est suspendu/)).toHaveCount(0, { timeout: millisecondsToSettle });
});

test("a client who sold options is called for margin until the trader records its pledge", {
  tag: "@nightly",
}, async ({ trader, otherTrader, client }) => {
  test.setTimeout(300_000);
  const ticket = await openTheTicketOfThePutAtTheMoney(client);
  await askForAPrice(ticket, putsSold);
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  await sellAtTheBid(ticket);

  const ledger = await theLedgerOf(trader);
  await issueTokens(ledger, await theLedgerOf(otherTrader), deskAccount);
  const calls = ledger.getByRole("region", { name: "Appels de marge ouverts" });
  const called = calls.getByTitle("Ouvrir ce compte");
  await expect(called).toHaveCount(1, { timeout: millisecondsToMeasureTheMargins });
  const clientId = (await called.textContent()) ?? "";
  await showTheTokensOf(client);
  await expect(client.getByText(/^Votre garantie ne suffit plus/)).toBeVisible({ timeout: 30_000 });

  await issueTokens(ledger, await theLedgerOf(otherTrader), clientId);
  await recordMovement(ledger, "Mise en garantie", tokensPledged);

  await expect(calls.getByText("Aucun appel de marge")).toBeVisible({ timeout: millisecondsToMeasureTheMargins });
  await expect(client.getByText(/^Votre garantie ne suffit plus/)).toHaveCount(0, { timeout: 30_000 });
});
