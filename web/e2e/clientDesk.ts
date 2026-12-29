import type { Locator, Page } from "@playwright/test";

async function openTheTicketAtTheMoney(client: Page, right: "Call" | "Put"): Promise<Locator> {
  await client
    .locator("tr.simple-chain-money-line + tr")
    .first()
    .getByRole("button", { name: new RegExp(`Demander un prix : ${right}`) })
    .last()
    .click({ timeout: 30_000 });
  return client.getByRole("region", { name: new RegExp(`^Ticket de prix .* ${right}$`) });
}

export function openTheTicketOfTheCallAtTheMoney(client: Page): Promise<Locator> {
  return openTheTicketAtTheMoney(client, "Call");
}

export function openTheTicketOfThePutAtTheMoney(client: Page): Promise<Locator> {
  return openTheTicketAtTheMoney(client, "Put");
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
