import { expect } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney, optionOf } from "./clientDesk";
import {
  blotterRowOf,
  contractsHeld,
  dollarDeltaHeld,
  priceOfThePurchase,
  showThePositions,
  showTheSettledRequests,
} from "./desk";
import { test } from "./people";
import { deskView } from "./signIn";

const quantity = 2;
const millisecondsToArchiveARequest = 120_000;

test("a client buys an option and the trader reads the same trade in the requests, the risk and the positions", {
  tag: "@smoke",
}, async ({ trader, client }) => {
  test.setTimeout(120_000);
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  await expect(ticket).toBeVisible();
  const option = await optionOf(ticket);
  await showThePositions(trader);
  const contractsBefore = await contractsHeld(trader, option);
  await deskView(trader, "Demandes de prix").click();
  const deltaBefore = await dollarDeltaHeld(trader, option.underlying);

  await askForAPrice(ticket, quantity);
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  const request = await blotterRowOf(trader, ticket);
  await expect(request, "the request reaches the trader while its price is live").toHaveAttribute("data-state", "open");
  await expect(request.getByRole("cell").nth(2)).toHaveText(String(quantity));

  const price = await priceOfThePurchase(ticket, quantity);

  await showTheSettledRequests(trader);
  await expect(request).toHaveAttribute("data-state", "settled");
  await expect(request).toContainText(`Achat ${price}`);
  await expect
    .poll(() => dollarDeltaHeld(trader, option.underlying), {
      message: "the desk sold calls, so its dollar delta went down",
    })
    .toBeLessThan(deltaBefore);

  await showThePositions(trader);
  await expect
    .poll(() => contractsHeld(trader, option), { message: `the desk sold ${quantity} ${option.positionName}` })
    .toBe(contractsBefore - quantity);
});

test("a client finds the trade in its activity once the desk has archived the request", { tag: "@nightly" }, async ({
  client,
}) => {
  test.setTimeout(millisecondsToArchiveARequest + 120_000);
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  await askForAPrice(ticket, quantity);
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  const price = await priceOfThePurchase(ticket, quantity);

  await client.getByRole("navigation", { name: "Navigation" }).getByRole("button", { name: "Activité" }).click();
  const requests = client.getByRole("list", { name: "Vos demandes de prix" });
  await expect(requests).toContainText(`Achat au prix de ${price}`, { timeout: millisecondsToArchiveARequest });
});
