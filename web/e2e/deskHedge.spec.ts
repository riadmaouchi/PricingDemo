import { expect, type Page } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney, optionOf } from "./clientDesk";
import { buyAtTheAsk, dollarDeltaHeld } from "./desk";
import { test } from "./people";
import { deskView } from "./signIn";

const venueRefusingEveryOrder = "OKX";

async function hedge(trader: Page, underlying: string) {
  const strip = trader.getByRole("region", { name: "Risque du desk" });
  const proposal = strip.locator(".risk-strip-hedge").filter({ hasText: underlying });
  await proposal.getByRole("button", { name: "Couvrir", exact: true }).click();
}

test("a trader hedges what a client bought: a venue refuses, its part goes to another one and the delta falls", {
  tag: "@nightly",
}, async ({ trader, client }) => {
  test.setTimeout(120_000);
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  const { underlying } = await optionOf(ticket);
  await askForAPrice(ticket, 2);
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+ · Valable/, { timeout: 20_000 });
  await buyAtTheAsk(ticket);
  await deskView(trader, "Demandes de prix").click();
  await expect.poll(async () => Math.abs(await dollarDeltaHeld(trader, underlying))).toBeGreaterThan(0);
  const deltaBefore = Math.abs(await dollarDeltaHeld(trader, underlying));

  await hedge(trader, underlying);

  await expect
    .poll(async () => Math.abs(await dollarDeltaHeld(trader, underlying)), {
      message: "the hedge takes the delta away",
    })
    .toBeLessThan(deltaBefore / 10);
  const orders = trader.locator("details").filter({ hasText: "Ordres envoyés aux plateformes" });
  await orders.locator("summary").click();
  const latestHedge = orders.locator("tbody").first();
  await expect(latestHedge.getByRole("row").filter({ hasText: venueRefusingEveryOrder }).first()).toContainText(
    "Refusé",
  );
  await expect(latestHedge.getByRole("row").filter({ hasText: "renvoi" }).first()).toContainText("Exécuté");
  await expect(latestHedge).toContainText("gain sur la meilleure plateforme seule");
});
