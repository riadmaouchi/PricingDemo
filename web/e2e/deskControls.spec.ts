import { expect, type Page } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney } from "./clientDesk";
import { test } from "./people";
import { quotingResumed } from "./signIn";

const contractsBeyondTheDeskLimit = 1_500;
const netVegaLimitAsked = "300000";

function riskStripOf(trader: Page) {
  return trader.getByRole("region", { name: "Risque du desk" });
}

async function haltQuoting(trader: Page, reason: string) {
  await riskStripOf(trader).locator(".desk-halt-open").click();
  const dialog = trader.getByRole("dialog");
  await dialog.getByLabel("Motif de la coupure").fill(reason);
  await dialog.locator("button[type=submit]").click();
  await expect(riskStripOf(trader)).toHaveAttribute("data-halted", "true");
}

test("a trader halts the desk: the client loses the price, gets no other one, then trades again once quoting resumes", {
  tag: "@nightly",
}, async ({ trader, client }) => {
  test.setTimeout(120_000);
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  await askForAPrice(ticket, 1);
  const buy = ticket.getByRole("button", { name: /^Acheter / });
  await expect(buy).toBeEnabled({ timeout: 20_000 });

  await haltQuoting(trader, `Scenario ${test.info().project.name}`);
  try {
    await expect(ticket.getByText("Retiré par le desk").first()).toBeVisible();
    await expect(buy).toHaveCount(0);
    for (const side of await ticket.locator(".quote-side").all()) {
      await expect(side).toBeDisabled();
    }
    await ticket.getByRole("button", { name: "Annuler la demande" }).click();
    await ticket.getByRole("button", { name: "Nouvelle demande" }).click();
    await askForAPrice(ticket, 1);
    await expect(ticket.getByRole("alert")).toContainText("Le desk a coupé tous les prix");
  } finally {
    await quotingResumed(trader);
  }

  await askForAPrice(ticket, 1);
  await expect(buy).toBeEnabled({ timeout: 20_000 });
  await ticket.getByRole("button", { name: "Annuler la demande" }).click();
});

test("a client asking for more contracts than the desk allows is told why and gets no price", {
  tag: "@nightly",
}, async ({ client }) => {
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  await askForAPrice(ticket, contractsBeyondTheDeskLimit);

  await expect(ticket.getByRole("alert")).toContainText("Quantité au-delà de la limite du desk");
  await expect(ticket.locator(".quote-side")).toHaveCount(0);
});

test("a limit rises only once another trader approves it, and goes back when one of them ends it", {
  tag: "@nightly",
}, async ({ trader, otherTrader }) => {
  test.setTimeout(120_000);
  const reason = `Scenario ${test.info().project.name} ${Date.now()}`;
  await riskStripOf(trader).getByRole("button", { name: "Relever une limite" }).click();
  await expect(trader.getByRole("dialog")).toBeVisible();
  expect(await trader.getByRole("dialog").evaluate((form) => form.scrollWidth - form.clientWidth)).toBeLessThanOrEqual(
    0,
  );
  await trader.getByRole("radio", { name: "Vega net" }).click();
  await trader.getByLabel("Nouvelle limite ($)").fill(netVegaLimitAsked);
  await trader.getByLabel("Raison", { exact: true }).fill(reason);
  await trader.getByRole("button", { name: "Demander", exact: true }).click();

  const raiseSeenBy = (page: Page) => riskStripOf(page).getByRole("listitem").and(page.getByTitle(reason));
  const asked = raiseSeenBy(trader);
  await expect(asked).toContainText("demande");
  await expect(asked.getByRole("button", { name: "Approuver" })).toHaveCount(0);

  await raiseSeenBy(otherTrader).getByRole("button", { name: "Approuver" }).click();
  await expect(asked).toContainText("jusqu'à minuit UTC, approuvé par");

  await asked.getByRole("button", { name: "Mettre fin" }).click();
  await expect(raiseSeenBy(otherTrader)).toHaveCount(0);
  await expect(asked).toHaveCount(0);
});
