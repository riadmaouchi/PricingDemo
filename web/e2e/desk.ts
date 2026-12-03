import { expect, type Locator, type Page } from "@playwright/test";

export async function chooseTheChristmasExpiry(page: Page) {
  const christmas = page.getByRole("radio", { name: /25 déc\./ });
  await christmas.click();
  await expect(christmas).toHaveAttribute("aria-checked", "true");
  await expect(page.getByTestId("spot-price")).toHaveText(/\d/);
}

export async function buyAtTheAsk(ticket: Locator) {
  for (let attempt = 1; attempt <= 3; attempt++) {
    const buy = ticket.getByRole("button", { name: /^Acheter / });
    await expect(buy).toBeEnabled();
    await buy.click();
    const outcome = ticket.getByRole("status").or(ticket.getByRole("alert"));
    await expect(outcome).toBeVisible({ timeout: 10_000 });
    if ((await ticket.getByRole("status").count()) > 0) {
      return;
    }
  }
}

export async function blotterRowOf(page: Page, ticket: Locator): Promise<Locator> {
  const requestId = await ticket.getAttribute("data-request-id");
  expect(requestId).not.toBeNull();
  return page.getByRole("region", { name: "Demandes de prix" }).locator(`tr[data-request-id="${requestId}"]`);
}

export async function requestDetailOf(row: Locator): Promise<Locator> {
  await row.getByRole("button").first().click();
  return row.page().getByRole("complementary", { name: "Détail de la demande" });
}
