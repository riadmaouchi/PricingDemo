import { expect, test } from "@playwright/test";
import { blotterRowOf, chooseTheTestExpiry, requestDetailOf } from "./desk";
import { deskView, signInAsDevelopmentAccount, signInAsTrader } from "./signIn";

test("a client account requests prices but sees neither the trader blotter nor anything to price", {
  tag: "@nightly",
}, async ({ page }) => {
  await signInAsDevelopmentAccount(page, "client");
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);

  await expect(deskView(page, "Demandes de prix")).toHaveCount(0);
  await expect(deskView(page, "Positions")).toHaveCount(0);
  await expect(deskView(page, "Paramètres et marks")).toHaveCount(0);
  await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Call / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Call$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/, { timeout: 20_000 });
  await ticket.getByRole("button", { name: "Annuler la demande" }).click();
  await expect(ticket.getByText("Annulée", { exact: true }).first()).toBeVisible();
});

test("the trader rejects a request with a reason, the client ticket shows it and the history records who did it", {
  tag: "@nightly",
}, async ({ page }) => {
  await signInAsTrader(page);
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
  await chooseTheTestExpiry(page);
  await page
    .getByRole("region", { name: "Détail de l'option" })
    .getByRole("button", { name: /^Demander un prix sur le Put / })
    .click();
  const ticket = page.getByRole("region", { name: /^Ticket de prix BTC .* Put$/ });
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/, { timeout: 20_000 });

  const request = await blotterRowOf(page, ticket);
  await deskView(page, "Demandes de prix").click();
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

  await deskView(page, "Chaîne d'options").click();
  await expect(ticket.getByRole("status")).toHaveText(`Refusé par le desk : ${reason}`);
});
