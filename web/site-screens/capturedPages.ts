import { expect, type Page } from "@playwright/test";

const daysThatShowACurve = 20;

export async function readInEnglish(page: Page, theme: string) {
  await page.evaluate((chosenTheme) => {
    window.localStorage.setItem("pricing-desk.language", "en");
    window.localStorage.setItem("pricing-desk.theme", chosenTheme);
  }, theme);
  await page.reload();
}

export async function skipTheGuide(client: Page) {
  const skip = client.getByRole("button", { name: /^(Passer le guide|Skip the guide)$/ });
  const isShown = await skip.waitFor({ timeout: 5_000 }).then(
    () => true,
    () => false,
  );
  if (isShown) {
    await skip.click();
  }
}

export async function chooseAnExpiryThatShowsACurve(page: Page) {
  const expiries = page.getByRole("navigation", { name: /^(Échéances|Expiries)$/ }).getByRole("radio");
  await expect(expiries.first()).toBeVisible();
  const daysAhead = (await expiries.allTextContents()).map((text) => Number(/[JD]-(\d+)/.exec(text)?.[1] ?? 0));
  const expiry = expiries.nth(daysAhead.findIndex((days) => days >= daysThatShowACurve));
  await expiry.click();
  await expect(expiry).toHaveAttribute("aria-checked", "true");
}
