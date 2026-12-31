import { fileURLToPath } from "node:url";
import { expect, type Page } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney } from "../e2e/clientDesk";
import { buyAtTheAsk } from "../e2e/desk";
import { test } from "../e2e/people";
import { deskView, viewSettled } from "../e2e/signIn";
import { chooseAnExpiryThatShowsACurve, readInEnglish, skipTheGuide } from "./capturedPages";

const filmsDirectory = new URL("../../site/src/assets/films/", import.meta.url);
const filmFile = (name: string) => fileURLToPath(new URL(`${name}.webm`, filmsDirectory));
const filmSize = { width: 1280, height: 800 };
const timeToRead = 1_200;

async function filmed(page: Page, name: string, scene: () => Promise<void>) {
  await viewSettled(page);
  await page.screencast.start({ path: filmFile(name), size: filmSize });
  await page.screencast.showActions({ duration: 700, style: { title: "display: none" } });
  await page.waitForTimeout(timeToRead);
  await scene();
  await page.waitForTimeout(timeToRead * 2);
  await page.screencast.stop();
}

test("a trader sees a request arrive and raises its volatility", async ({ trader, client }) => {
  await skipTheGuide(client);
  await chooseAnExpiryThatShowsACurve(client);
  await trader.setViewportSize(filmSize);
  await readInEnglish(trader, "terminal");
  await deskView(trader, "Requests for stream").click();
  const ticket = await openTheTicketOfTheCallAtTheMoney(client);
  await filmed(trader, "trader-prices-a-request", async () => {
    await askForAPrice(ticket, 5);
    await expect(ticket.getByTestId("quote-validity")).toBeVisible({ timeout: 20_000 });
    const request = trader.locator(`tr[data-request-id="${await ticket.getAttribute("data-request-id")}"]`);
    await expect(request).toBeVisible();
    await trader.waitForTimeout(timeToRead);
    await request.getByRole("button").first().click();
    const detail = trader.getByRole("complementary", { name: "Request detail" });
    await trader.waitForTimeout(timeToRead);
    await detail.getByRole("button", { name: "Raise the volatility by 0.5 pt" }).click();
    await expect(detail).toContainText("Volatility shifted");
  });
});

test("a client asks for a price and buys", async ({ client }) => {
  await client.setViewportSize(filmSize);
  await skipTheGuide(client);
  await readInEnglish(client, "terminal");
  await chooseAnExpiryThatShowsACurve(client);
  const moneyLine = client.locator("tr.simple-chain-money-line + tr").first();
  await expect(moneyLine).toBeVisible({ timeout: 30_000 });

  await filmed(client, "client-buys-an-option", async () => {
    await moneyLine
      .getByRole("button", { name: /Request a price: Call/ })
      .last()
      .click();
    const ticket = client.getByRole("region", { name: /^Price ticket .* Call$/ });
    await client.waitForTimeout(timeToRead);
    await ticket.getByRole("textbox", { name: "Quantity" }).fill("2");
    await ticket.getByRole("button", { name: "Request a price" }).click();
    const buy = ticket.getByRole("button", { name: /^Buy / });
    await expect(buy).toBeEnabled({ timeout: 20_000 });
    await client.waitForTimeout(timeToRead);
    await buyAtTheAsk(ticket);
  });
});
