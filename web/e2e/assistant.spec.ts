import { expect, type Page, test } from "@playwright/test";
import { blotterRowOf, chooseTheTestExpiry } from "./desk";
import { deskView, openTheChainView, signInAsTrader } from "./signIn";

const panelBesideTheChain = (page: Page) => page.getByRole("combobox", { name: "Panneau à côté de la chaîne" });

async function openTheAssistant(page: Page) {
  await panelBesideTheChain(page).selectOption("assistant");
  const assistant = page.getByRole("region", { name: "Assistant du desk" });
  await expect(assistant).toBeVisible();
  const ask = async (question: string) => {
    await assistant.getByRole("textbox", { name: "Votre question" }).fill(question);
    await assistant.getByRole("button", { name: "Demander", exact: true }).click();
  };
  return { assistant, ask };
}

let panelOfTheTrader = "none";

test.skip(
  !process.env.CI && !process.env.SIMULATED_ASSISTANT,
  "a question to a real model is billed: set SIMULATED_ASSISTANT on a platform whose model is simulated",
);

test.beforeEach(async ({ page }) => {
  await signInAsTrader(page);
  panelOfTheTrader = await panelBesideTheChain(page).inputValue();
});

test.afterEach(async ({ page }) => {
  await openTheChainView(page);
  await panelBesideTheChain(page).selectOption(panelOfTheTrader);
});

test("the assistant reads the spot of the desk and tells what it read", { tag: "@smoke" }, async ({ page }) => {
  const { assistant, ask } = await openTheAssistant(page);

  await ask('describe_spot {"underlyingSymbol":"BTC"}');

  const conversation = assistant.getByRole("log");
  await expect(conversation).toContainText("A lu : le spot", { timeout: 30_000 });
  await expect(conversation).toContainText(/The desk answered: \{\s*"underlyingSymbol": "BTC",\s*"compositeSpot": \d/);
});

test("the assistant proposes to withdraw a price, which stays until the trader approves", {
  tag: "@smoke",
}, async ({ page }) => {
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
  const requestId = await ticket.getAttribute("data-request-id");
  const { assistant, ask } = await openTheAssistant(page);

  await ask(`propose_pull {"requestId":"${requestId}","why":"two venues disagree"}`);

  const proposed = assistant.getByRole("region", { name: "Actions proposées" });
  await expect(proposed).toContainText("two venues disagree", { timeout: 30_000 });
  await expect(ticket.getByTestId("quote-validity")).toHaveText(/Cotation n° \d+/);
  await proposed.getByRole("button", { name: "Approuver : Retirer le prix" }).click();
  await expect(proposed).toContainText("Retirer le prix · faite", { timeout: 15_000 });

  await deskView(page, "Demandes de prix").click();
  await expect(request).toContainText("Retiré");
});
