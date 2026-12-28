import type { Locator, Page } from "@playwright/test";

export async function openTheTicketOfTheCallAtTheMoney(client: Page): Promise<Locator> {
  await client
    .locator("tr.simple-chain-row--at-the-money")
    .first()
    .getByRole("button", { name: /Demander un prix : Call/ })
    .last()
    .click({ timeout: 30_000 });
  return client.getByRole("region", { name: /^Ticket de prix .* Call$/ });
}

export async function askForAPrice(ticket: Locator, quantity: number) {
  await ticket.getByRole("textbox", { name: "Quantité" }).fill(String(quantity));
  await ticket.getByRole("button", { name: "Demander un prix" }).click();
}

export type TradedOption = { underlying: string; positionName: string };

export async function optionOf(ticket: Locator): Promise<TradedOption> {
  const option = ((await ticket.getAttribute("aria-label")) ?? "").replace(/^Ticket de prix /, "");
  return { underlying: option.split(" ")[0] ?? "", positionName: option.replace(/ Call$/, " C") };
}
