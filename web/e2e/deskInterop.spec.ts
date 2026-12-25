import { expect, test } from "@playwright/test";
import { deskView, signInAsTrader } from "./signIn";

type HeardContext = { type: string; id?: { ticker?: string } };
type DesktopForTests = {
  broadcasts: HeardContext[];
  raise: ((context: HeardContext) => Promise<void>) | null;
};

test("another application of the desk opens a chain of the cockpit", { tag: "@smoke" }, async ({ page }) => {
  await page.addInitScript(() => {
    const desktop: DesktopForTests = { broadcasts: [], raise: null };
    const listener = { unsubscribe: async () => {} };
    Object.assign(window, {
      desktopForTests: desktop,
      fdc3: {
        broadcast: async (context: HeardContext) => {
          desktop.broadcasts.push(context);
        },
        addContextListener: async () => listener,
        addIntentListener: async (_intent: string, handler: (context: HeardContext) => Promise<void>) => {
          desktop.raise = handler;
          return listener;
        },
      },
    });
  });
  const broadcasts = () =>
    page.evaluate(() => (window as unknown as { desktopForTests: DesktopForTests }).desktopForTests.broadcasts);
  await signInAsTrader(page);
  await deskView(page, "Positions").click();
  await expect(page).toHaveURL(/\/positions$/);
  await page.waitForFunction(
    () => (window as unknown as { desktopForTests: DesktopForTests }).desktopForTests.raise !== null,
  );

  await page.evaluate(() =>
    (window as unknown as { desktopForTests: DesktopForTests }).desktopForTests.raise?.({
      type: "fdc3.instrument",
      id: { ticker: "ETH" },
    }),
  );

  await expect(page).toHaveURL(/\/chain\/ETH/);
  await expect.poll(broadcasts).toEqual([{ type: "fdc3.instrument", name: "ETH", id: { ticker: "ETH" } }]);
});
