import type { Page } from "@playwright/test";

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
