import { expect, type Locator, type Page } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney } from "./clientDesk";
import { amountOf, blotterRowOf, buyAtTheAsk, showTheSettledRequests } from "./desk";
import { test } from "./people";
import { deskView } from "./signIn";

const quantity = 2;
const millisecondsToArchiveARequest = 120_000;

type TradedOption = { underlying: string; positionName: string };

async function optionOf(ticket: Locator): Promise<TradedOption> {
  const option = ((await ticket.getAttribute("aria-label")) ?? "").replace(/^Ticket de prix /, "");
  return { underlying: option.split(" ")[0] ?? "", positionName: option.replace(/ Call$/, " C") };
}

async function dollarDeltaHeld(trader: Page, underlying: string): Promise<number> {
  const exposure = trader.getByRole("region", { name: "Exposition nette du desk" });
  await expect(exposure).toBeVisible();
  const [line] = await exposure
    .getByRole("listitem")
    .filter({ hasText: `${underlying} Δ` })
    .allTextContents();
  return line === undefined ? 0 : amountOf(/Δ (.+?) \$/.exec(line)?.[1] ?? "");
}

async function contractsHeld(trader: Page, option: TradedOption): Promise<number> {
  const row = trader
    .getByRole("region", { name: "Positions du desk" })
    .getByRole("row")
    .filter({ has: trader.getByRole("cell", { name: option.positionName, exact: true }) });
  return (await row.count()) === 0 ? 0 : amountOf((await row.first().getByRole("cell").nth(1).textContent()) ?? "");
}

async function showThePositions(trader: Page) {
  await deskView(trader, "Positions").click();
  const positions = trader.getByRole("region", { name: "Positions du desk" });
  await expect(positions).toBeVisible();
  await expect(positions.locator(".loading-state")).toHaveCount(0);
}

async function priceOfThePurchase(ticket: Locator): Promise<string> {
  await buyAtTheAsk(ticket);
  const receipt = ticket.getByRole("status").getByText(/^Achat de /);
  await expect(receipt).toBeVisible();
  const [, bought, price] = /^Achat de (\S+) à (.+)$/.exec((await receipt.textContent()) ?? "") ?? [];
  expect(bought).toBe(String(quantity));
  return price ?? "";
}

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

  const price = await priceOfThePurchase(ticket);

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
  const price = await priceOfThePurchase(ticket);

  await client.getByRole("navigation", { name: "Navigation" }).getByRole("button", { name: "Activité" }).click();
  const requests = client.getByRole("list", { name: "Vos demandes de prix" });
  await expect(requests).toContainText(`Achat au prix de ${price}`, { timeout: millisecondsToArchiveARequest });
});
