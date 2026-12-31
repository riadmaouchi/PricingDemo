import { expect, type Locator, type Page, test } from "@playwright/test";
import { deskView, developmentAccount, signInAsTrader, signInOnKeycloak } from "./signIn";

const clientSite = process.env.CLIENT_SITE_URL ?? "https://localhost:5174";

async function boxOf(locator: Locator) {
  const box = await locator.boundingBox();
  if (box === null) {
    throw new Error("the widget is not on screen");
  }
  return box;
}

async function dragBy(page: Page, from: Locator, dx: number, dy: number) {
  const box = await boxOf(from);
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.down();
  await page.mouse.move(box.x + box.width / 2 + dx / 2, box.y + box.height / 2 + dy / 2, { steps: 5 });
  await page.mouse.move(box.x + box.width / 2 + dx, box.y + box.height / 2 + dy, { steps: 5 });
  await page.mouse.up();
}

async function openTheStartingLayout(page: Page) {
  await deskView(page, "Mes espaces").click();
  const workspace = page.getByRole("region", { name: "Espaces de travail" });
  await expect(workspace).toBeVisible({ timeout: 30_000 });
  await workspace.getByRole("button", { name: "Disposition de départ" }).click();
  return workspace;
}

test.describe("workspaces of a trader on a 1280 px screen", { tag: "@nightly" }, () => {
  test.use({ viewport: { width: 1280, height: 900 } });

  test("start on the trading station, move a widget by its title, widen it by its edge, arrange it with the keyboard", async ({
    page,
  }) => {
    await signInAsTrader(page);
    const workspace = await openTheStartingLayout(page);
    const frames = workspace.locator(".workspace-widget-frame");
    await expect(frames).toHaveCount(5);
    expect(await frames.evaluateAll((all) => all.map((frame) => frame.getAttribute("aria-label")))).toEqual([
      "Demandes à traiter",
      "Chaîne d'options",
      "Positions du sous-jacent",
      "Couvertures",
      "Ticket",
    ]);
    for (const frame of await frames.all()) {
      const box = await boxOf(frame);
      expect(box.x + box.width).toBeLessThanOrEqual(1280);
    }

    const hedges = workspace
      .getByTestId("workspace-widget")
      .filter({ has: page.getByRole("region", { name: "Couvertures" }) });
    const before = await boxOf(hedges);
    await dragBy(page, hedges.locator(".workspace-widget-handle"), -200, 0);
    await expect.poll(async () => (await boxOf(hedges)).x).toBeLessThan(before.x - 50);

    const chain = workspace
      .getByTestId("workspace-widget")
      .filter({ has: page.getByRole("region", { name: "Chaîne d'options" }) });
    const atFirst = await boxOf(chain);
    await dragBy(page, chain.locator(".react-resizable-handle-s"), 0, 120);
    await expect.poll(async () => (await boxOf(chain)).height).toBeGreaterThan(atFirst.height + 60);

    const grown = await boxOf(chain);
    await chain.getByRole("button", { name: "Disposer Chaîne d'options au clavier" }).click();
    await page.getByRole("button", { name: "Raccourcir Chaîne d'options" }).click();
    await expect.poll(async () => (await boxOf(chain)).height).toBeLessThan(grown.height);
    await page.keyboard.press("Escape");

    await workspace.getByRole("button", { name: "Disposition de départ" }).click();
    await expect(frames).toHaveCount(5);
  });

  test("the chain and its smile follow the expiry the trader picks", async ({ page }) => {
    await signInAsTrader(page);
    const workspace = await openTheStartingLayout(page);
    await workspace.getByRole("combobox", { name: "Ajouter" }).selectOption("smile");
    const expiries = page.getByRole("radiogroup", { name: "Échéance" }).getByRole("radio");
    await expect(expiries.first()).toBeVisible();
    const next = expiries.nth(1);
    await next.click();
    await expect(next).toHaveAttribute("aria-checked", "true");

    const smile = workspace.getByRole("region", { name: "Smile" });
    await expect(smile.getByText("Choisissez une échéance pour voir son smile.")).toHaveCount(0);
    await expect(
      workspace.getByRole("region", { name: "Chaîne d'options" }).locator(".ag-root-wrapper").first(),
    ).toBeVisible();
  });
});

test.describe("workspaces of a client on a phone", { tag: "@nightly" }, () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("stack the designed trade page in reading order, within the width of the phone", async ({ page }) => {
    const { username, password } = developmentAccount("client");
    await page.goto(`${clientSite}/`);
    await page.getByRole("link", { name: "Se connecter" }).click();
    await signInOnKeycloak(page, username, password);
    const navigation = page.getByRole("navigation", { name: "Navigation" });
    await navigation.getByRole("button", { name: "Espaces" }).click();
    const workspace = page.getByRole("region", { name: "Espaces de travail" });
    await expect(workspace).toBeVisible({ timeout: 30_000 });
    await workspace.getByRole("tab", { name: "Trader" }).click();
    await workspace.getByRole("button", { name: "Disposition de départ" }).click();

    const stack = workspace.getByRole("list", { name: "Trader" });
    await expect(stack.locator(":scope > li")).toHaveCount(1);
    const tradePage = stack.getByRole("region", { name: "Trader" });
    await expect(tradePage.getByRole("textbox", { name: /lettres/ })).toBeVisible();
    const box = await boxOf(stack);
    expect(box.x + box.width).toBeLessThanOrEqual(390);
  });
});
