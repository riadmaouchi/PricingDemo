import { fileURLToPath } from "node:url";
import { expect, type Page } from "@playwright/test";
import { askForAPrice, openTheTicketOfTheCallAtTheMoney, openTheTicketOfThePutAtTheMoney } from "../e2e/clientDesk";
import { buyAtTheAsk, chooseTheTestExpiry, sellAtTheBid } from "../e2e/desk";
import { test } from "../e2e/people";
import { deskView, viewSettled } from "../e2e/signIn";

const screensDirectory = new URL("../../site/src/assets/screens/", import.meta.url);
const screenFile = (name: string) => fileURLToPath(new URL(`${name}.png`, screensDirectory));
const pricesSettled = 2_500;

const cockpitViews = [
  ["station", "Trading station"],
  ["requests", "Requests for stream"],
  ["chain", "Option chain"],
  ["workspaces", "My workspaces"],
  ["positions", "Positions"],
  ["review", "Review"],
  ["parameters", "Parameters and marks"],
  ["markets", "Markets"],
  ["operations", "Operations"],
] as const;

async function readInEnglish(page: Page, theme: string) {
  await page.evaluate((chosenTheme) => {
    window.localStorage.setItem("pricing-desk.language", "en");
    window.localStorage.setItem("pricing-desk.theme", chosenTheme);
  }, theme);
  await page.reload();
}

async function capture(page: Page, name: string) {
  await viewSettled(page);
  await page.waitForTimeout(pricesSettled);
  await page.screenshot({ path: screenFile(name) });
}

async function skipTheGuide(client: Page) {
  const skip = client.getByRole("button", { name: /^(Passer le guide|Skip the guide)$/ });
  const isShown = await skip.waitFor({ timeout: 5_000 }).then(
    () => true,
    () => false,
  );
  if (isShown) {
    await skip.click();
  }
}

test("a client trades first, so the screens have something to tell", async ({ client }) => {
  await skipTheGuide(client);
  const call = await openTheTicketOfTheCallAtTheMoney(client);
  await askForAPrice(call, 3);
  await buyAtTheAsk(call);
  const put = await openTheTicketOfThePutAtTheMoney(client);
  await askForAPrice(put, 2);
  await sellAtTheBid(put);
});

for (const theme of ["terminal", "day"]) {
  test(`the cockpit of a trader in the ${theme} theme, while a client waits for a price`, async ({
    trader,
    client,
  }) => {
    await chooseTheTestExpiry(trader);
    await skipTheGuide(client);
    await readInEnglish(trader, theme);
    await askForAPrice(await openTheTicketOfTheCallAtTheMoney(client), 5);
    for (const [file, view] of cockpitViews) {
      await deskView(trader, view).click();
      if (file === "chain") {
        await expect(trader.getByTestId("spot-price")).toHaveText(/\d/);
      }
      if (file === "workspaces") {
        await trader.getByRole("button", { name: "Starting layout" }).click();
      }
      await capture(trader, `cockpit-${file}-${theme}`);
    }
  });
}

test("the client site, on a desk and on a phone", async ({ client }) => {
  await skipTheGuide(client);
  await readInEnglish(client, "terminal");
  const navigation = client.getByRole("navigation", { name: "Navigation" });
  await expect(navigation).toBeVisible();
  for (const section of ["Trade", "Portfolio", "Markets"]) {
    await navigation.getByRole("button", { name: section, exact: true }).click();
    await capture(client, `client-${section.toLowerCase()}`);
  }
  await navigation.getByRole("button", { name: "Trade", exact: true }).click();
  const display = client.getByRole("group", { name: "Display" });
  await display.getByRole("button", { name: "Simple" }).click();
  await capture(client, "client-simple");
  await display.getByRole("button", { name: "Expert" }).click();
  await client.setViewportSize({ width: 390, height: 844 });
  await capture(client, "client-phone");
});
