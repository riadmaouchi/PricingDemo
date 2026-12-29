import { type Browser, test as base, type Page } from "@playwright/test";
import { signInAsTheOtherTrader, signInAsTrader, signInOnTheClientSite } from "./signIn";

type People = { trader: Page; otherTrader: Page; client: Page };

async function inABrowserOfTheirOwn(
  browser: Browser,
  signIn: (page: Page) => Promise<void>,
  use: (page: Page) => Promise<void>,
) {
  const context = await browser.newContext();
  try {
    const page = await context.newPage();
    await signIn(page);
    await use(page);
  } finally {
    await context.close();
  }
}

export const test = base.extend<People>({
  trader: ({ browser }, use) => inABrowserOfTheirOwn(browser, signInAsTrader, use),
  otherTrader: ({ browser }, use) => inABrowserOfTheirOwn(browser, signInAsTheOtherTrader, use),
  client: ({ browser }, use) => inABrowserOfTheirOwn(browser, signInOnTheClientSite, use),
});
