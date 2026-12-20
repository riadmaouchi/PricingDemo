import { expect, test } from "@playwright/test";
import { signInAsTrader } from "./signIn";

test("a trader calibrates bitcoin and ether from the market sources", { tag: "@calibration" }, async ({ page }) => {
  await signInAsTrader(page);

  const calibration = await page.request.post("/api/pricing-parameters/underlying-pricing-parameters/calibrations", {
    headers: { "X-CSRF": "1" },
    data: { underlyingSymbols: ["BTC", "ETH"] },
  });

  expect(calibration.status()).toBe(200);
  const outcomes: { underlyingSymbol: string; isCalibrated: boolean }[] = await calibration.json();
  expect(outcomes.map((outcome) => [outcome.underlyingSymbol, outcome.isCalibrated])).toEqual([
    ["BTC", true],
    ["ETH", true],
  ]);
});
