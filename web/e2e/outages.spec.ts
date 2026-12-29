import { expect, type Locator } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney, optionOf } from "./clientDesk";
import { blotterRowOf, contractsHeld, priceOfThePurchase, showThePositions, showTheSettledRequests } from "./desk";
import { test } from "./people";
import { breakablePlatform, loseEveryPricingSilo, pricingSiloReady, withoutMarketData } from "./platformOutages";
import { deskView, openTheChainView } from "./signIn";

const quantity = 2;
const millisecondsToRecover = 90_000;

const hittablePrices = (ticket: Locator) => ticket.locator(".quote-side:enabled");

test.skip(!breakablePlatform, "these scenarios stop services: KUBE_CONTEXT names the platform they may break");
test.describe.configure({ timeout: 300_000 });

test("a request outlives the pricing engine: its price goes away, comes back, and the client trades once", {
  tag: "@outage",
}, async ({ trader, client }) => {
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  const option = await optionOf(ticket);
  await showThePositions(trader);
  const contractsBefore = await contractsHeld(trader, option);
  await askForAPrice(ticket, quantity);
  await expect(hittablePrices(ticket)).not.toHaveCount(0, { timeout: 20_000 });

  loseEveryPricingSilo();
  await expect(hittablePrices(ticket), "no price is hittable while the engine is away").toHaveCount(0);
  await expect(hittablePrices(ticket), "the same request is priced again").not.toHaveCount(0, {
    timeout: millisecondsToRecover,
  });
  await priceOfThePurchase(ticket, quantity);

  await expect
    .poll(() => contractsHeld(trader, option), { timeout: millisecondsToRecover })
    .toBe(contractsBefore - quantity);
});

test("a trade given just before the pricing engine is lost is booked once and still read by the trader", {
  tag: "@outage",
}, async ({ trader, client }) => {
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  const option = await optionOf(ticket);
  await showThePositions(trader);
  const contractsBefore = await contractsHeld(trader, option);
  await askForAPrice(ticket, quantity);
  await expect(hittablePrices(ticket)).not.toHaveCount(0, { timeout: 20_000 });
  const price = await priceOfThePurchase(ticket, quantity);

  loseEveryPricingSilo();
  pricingSiloReady();

  await deskView(trader, "Demandes de prix").click();
  const request = await blotterRowOf(trader, ticket);
  await expect(async () => {
    await showTheSettledRequests(trader);
    await expect(request).toHaveAttribute("data-state", "settled", { timeout: 2_000 });
  }).toPass({ timeout: millisecondsToRecover });
  await expect(request).toContainText(`Achat ${price}`);
  await showThePositions(trader);
  await expect
    .poll(() => contractsHeld(trader, option), { timeout: millisecondsToRecover })
    .toBe(contractsBefore - quantity);
});

test("without market data the trader is warned, the client can hit nothing, and prices return with the market", {
  tag: "@outage",
}, async ({ trader, client }) => {
  await openTheChainView(trader);
  await expect(trader.locator(".ticker-item--ok")).toBeVisible({ timeout: 30_000 });
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  await askForAPrice(ticket, quantity);
  await expect(hittablePrices(ticket)).not.toHaveCount(0, { timeout: 20_000 });

  await withoutMarketData(async () => {
    await expect(trader.locator(".ticker-item--alert")).toBeVisible({ timeout: 60_000 });
    await expect(hittablePrices(ticket)).toHaveCount(0, { timeout: 60_000 });
  });

  await expect(trader.locator(".ticker-item--ok")).toBeVisible({ timeout: millisecondsToRecover });
  await expect(async () => {
    const again = ticket.getByRole("button", { name: "Nouvelle demande" });
    if ((await again.count()) > 0) {
      await again.click();
      await askForAPrice(ticket, quantity);
    }
    await expect(hittablePrices(ticket)).not.toHaveCount(0, { timeout: 10_000 });
  }).toPass({ timeout: millisecondsToRecover });
});
