import { expect, test } from "@playwright/test";
import { blotterRowOf, chooseTheChristmasExpiry, requestDetailOf } from "./desk";
import { signInAsDevelopmentAccount, signInAsTrader } from "./signIn";

test("a client account requests prices but sees neither the trader blotter nor anything to price", async ({ page }) => {
  await signInAsDevelopmentAccount(page, "client");
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);

  await expect(page.getByRole("radio", { name: "Demandes de prix" })).toHaveCount(0);
  await expect(page.getByRole("radio", { name: "Positions" })).toHaveCount(0);
  await expect(page.getByRole("radio", { name: "Paramètres et marks" })).toHaveCount(0);
  await chooseTheChristmasExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/, { timeout: 20_000 });
  await ticket.getByRole("button", { name: "Annuler la demande" }).click();
  await expect(ticket.getByText("Annulé")).toBeVisible();
});

test("the trader rejects a request with a reason, the client ticket shows it and the history records who did it", async ({
  page,
}) => {
  await signInAsTrader(page);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheChristmasExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Put / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Put$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/, { timeout: 20_000 });

  const request = await blotterRowOf(page, ticket);
  await page.getByRole("radio", { name: "Demandes de prix" }).click();
  const reason = `Size too large for this expiry ${test.info().project.name} ${Date.now()}`;
  const detail = await requestDetailOf(request);
  await detail.getByLabel("Motif du refus").fill(reason);
  await detail.getByRole("button", { name: "Refuser" }).click();
  await expect(request).toContainText("Refusé par le desk");
  await expect(request).toContainText(reason);
  await expect(
    detail
      .getByRole("list", { name: /Historique de la demande/ })
      .getByRole("listitem")
      .first(),
  ).toContainText(new RegExp(`Refus ${reason} par trader`));

  await page.getByRole("radio", { name: "Chaîne d'options" }).click();
  await expect(ticket.getByRole("status")).toHaveText(`Refusé par le desk : ${reason}`);
});
