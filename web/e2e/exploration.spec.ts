import { expect, test } from "@playwright/test";
import { deskView, signInAsTrader } from "./signIn";

test("the free exploration draws in a frame that reaches neither the desk nor its APIs @smoke", async ({ page }) => {
  await signInAsTrader(page);
  await deskView(page, "Demandes de prix").click();
  await page.getByRole("button", { name: "Analyse des demandes" }).click();
  await page.getByRole("button", { name: "Explorer librement" }).click();

  await expect(page.locator('.exploration-frame[data-state="shown"]')).toBeVisible({ timeout: 60_000 });

  const exploration = page.frames().find((frame) => frame.parentFrame() === page.mainFrame());
  if (!exploration) {
    throw new Error("the exploration is not framed");
  }
  const desk = new URL(page.url()).origin;
  expect(new URL(exploration.url()).origin).not.toBe(desk);
  const reached = await exploration.evaluate(async (deskOrigin) => {
    const attempts = {
      desk: async () => window.parent.document.title,
      api: () => fetch(`${deskOrigin}/api/positions/`),
    };
    const outcomes: string[] = [];
    for (const [name, attempt] of Object.entries(attempts)) {
      await attempt().then(
        () => outcomes.push(name),
        () => undefined,
      );
    }
    return outcomes;
  }, desk);
  expect(reached).toEqual([]);
});
