import { expect, type Locator, type Page } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney, optionOf } from "./clientDesk";
import { amountOf, buyAtTheAsk, dollarDeltaHeld } from "./desk";
import { test } from "./people";
import { deskView } from "./signIn";

const venueRefusingEveryOrder = "OKX";

function hedgeProposed(trader: Page, underlying: string): Locator {
  return trader
    .getByRole("region", { name: "Risque du desk" })
    .locator(".risk-strip-hedge")
    .filter({ hasText: underlying });
}

async function dollarsProposed(proposal: Locator): Promise<number> {
  const [text = ""] = await proposal.allTextContents();
  return amountOf(/\(([^()]+) \$\)/.exec(text)?.[1] ?? "0");
}

test("a trader hedges what a client bought: a venue refuses, its part goes to another one and the delta falls", {
  tag: "@nightly",
}, async ({ trader, client }) => {
  test.setTimeout(120_000);
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  const { underlying } = await optionOf(ticket);
  await deskView(trader, "Demandes de prix").click();
  const deltaBeforeTheTrade = await dollarDeltaHeld(trader, underlying);
  await askForAPrice(ticket, 2);
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  await buyAtTheAsk(ticket);
  await expect.poll(() => dollarDeltaHeld(trader, underlying)).toBeLessThan(deltaBeforeTheTrade);
  const deltaToHedge = Math.abs(await dollarDeltaHeld(trader, underlying));
  const proposal = hedgeProposed(trader, underlying);
  await expect
    .poll(async () => Math.abs((await dollarsProposed(proposal)) - deltaToHedge), {
      message: "the proposed hedge covers the delta of the trade",
    })
    .toBeLessThan(deltaToHedge / 20);

  await proposal.getByRole("button", { name: "Couvrir", exact: true }).click();

  await expect
    .poll(async () => Math.abs(await dollarDeltaHeld(trader, underlying)), {
      message: "the hedge takes the delta away",
    })
    .toBeLessThan(deltaToHedge / 10);
  const orders = trader.locator("details").filter({ hasText: "Ordres envoyés aux plateformes" });
  await orders.locator("summary").click();
  const latestHedge = orders.locator("tbody").first();
  const refusedOrder = latestHedge
    .getByRole("row")
    .filter({ has: trader.getByRole("cell", { name: venueRefusingEveryOrder, exact: true }) });
  await expect(refusedOrder.first()).toContainText("Refusé");
  await expect(latestHedge.getByRole("row").filter({ hasText: "renvoi" }).first()).toContainText("Exécuté");
  await expect(latestHedge).toContainText("gain sur la meilleure plateforme seule");
});
