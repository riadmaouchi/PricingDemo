import { writeFileSync } from "node:fs";
import { DeskHttpSession } from "./deskHttpSession.ts";
import { asksForANewPassword, formAction, hiddenFields } from "./deskSignIn.ts";

const deskUrl = process.env.DESK_URL ?? "https://localhost:5173";
const trader = process.env.TRADER ?? "trader";
const traderPassword = process.env.TRADER_PASSWORD ?? "trader";
const traderNewPassword = process.env.TRADER_NEW_PASSWORD ?? traderPassword;
const session = new DeskHttpSession(process.env.COOKIE_JAR);
writeFileSync(session.cookieJar, "");

function check(description: string, actual: string, expected: string): void {
  console.log(`${description.padEnd(48)} ${actual}`);
  if (actual !== expected) {
    throw new Error(`${description}: expected ${expected}`);
  }
}

try {
  const loginPage = session.call("-L", `${deskUrl}/bff/login?returnUrl=/`);
  let formPost = session.call("-L", "--data-urlencode", `username=${trader}`, "--data-urlencode", `password=${traderPassword}`, formAction(loginPage));
  if (asksForANewPassword(formPost)) {
    formPost = session.call("-L", "--data-urlencode", `password-new=${traderNewPassword}`, "--data-urlencode", `password-confirm=${traderNewPassword}`, formAction(formPost));
    console.log(`first sign-in: password of ${trader} updated as required by the realm`);
  }
  check("OIDC callback redirects back to the desk", session.status("--data", hiddenFields(formPost).toString(), formAction(formPost)), "302");
  check("signed-in trader session", session.status(`${deskUrl}/bff/user`), "200");
  check("API call without anti-forgery header refused", session.status(`${deskUrl}/api/instruments/underlyings`), "400");
  check("API call with the trader token", session.status("-H", "X-CSRF: 1", `${deskUrl}/api/instruments/underlyings`), "200");
  check("pricing parameters readable", session.status("-H", "X-CSRF: 1", `${deskUrl}/api/pricing-parameters/underlying-pricing-parameters`), "200");
  console.log(`Smoke test passed for ${trader} on ${deskUrl}`);
} finally {
  session.close();
}
