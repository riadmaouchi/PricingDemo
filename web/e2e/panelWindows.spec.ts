import { expect, test } from "@playwright/test";
import { deskView, signInAsTrader } from "./signIn";

test("a trader puts the requests for stream in a window of their own and keeps the desk where it was", {
  tag: "@smoke",
}, async ({ page }) => {
  await signInAsTrader(page);
  await deskView(page, "Demandes de prix").click();
  await expect(page).toHaveURL(/\/requests$/);

  const opened = page.waitForEvent("popup");
  await page.getByRole("button", { name: "Ouvrir Demandes de prix dans une autre fenêtre" }).click();
  const panel = await opened;

  await expect(panel).toHaveURL(/\/panel\/requests$/);
  await expect(panel).toHaveTitle(/^(\(\d+\) )?Demandes de prix · /);
  await expect(panel.getByRole("navigation", { name: "Vues du desk" })).toHaveCount(0);
  await expect(panel.locator(".status-bar")).toBeVisible();

  await deskView(page, "Positions").click();
  await expect(page).toHaveURL(/\/positions$/);
  await expect(panel).toHaveURL(/\/panel\/requests$/);

  await panel.reload();
  await expect(panel).toHaveURL(/\/panel\/requests$/);
  await expect(panel.getByRole("navigation", { name: "Vues du desk" })).toHaveCount(0);
});
