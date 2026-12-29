import { type Browser, test as base, type Page, type TestInfo } from "@playwright/test";
import { signInAsTheOtherTrader, signInAsTrader, signInOnTheClientSite } from "./signIn";

type People = { trader: Page; otherTrader: Page; client: Page };

async function inABrowserOfTheirOwn(
  browser: Browser,
  signIn: (page: Page) => Promise<void>,
  use: (page: Page) => Promise<void>,
  testInfo: TestInfo,
) {
  const context = await browser.newContext(
    process.env.FILMS_THE_SCENARIOS ? { recordVideo: { dir: testInfo.outputPath("videos") } } : {},
  );
  try {
    const page = await context.newPage();
    await signIn(page);
    await use(page);
  } finally {
    await context.close();
  }
}

export const test = base.extend<People>({
  trader: ({ browser }, use, testInfo) => inABrowserOfTheirOwn(browser, signInAsTrader, use, testInfo),
  otherTrader: ({ browser }, use, testInfo) => inABrowserOfTheirOwn(browser, signInAsTheOtherTrader, use, testInfo),
  client: ({ browser }, use, testInfo) => inABrowserOfTheirOwn(browser, signInOnTheClientSite, use, testInfo),
});
