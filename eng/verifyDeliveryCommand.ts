import { readFileSync } from "node:fs";
import { join } from "node:path";
import { chainWatchEnvironmentOf, chainWatchOf, deliveryProblemsOf, nearestExpiryOf } from "./deliveryVerification.ts";
import { DeskHttpSession } from "./deskHttpSession.ts";
import { output, repositoryRoot } from "./externalCommands.ts";
import { sessionCookieOf } from "./platformResilience.ts";

export function verifyDelivery(deskUrl: string, underlyingSymbol = "BTC", watchSeconds = 20): void {
  const session = new DeskHttpSession();
  try {
    output(process.execPath, [join(repositoryRoot, "eng", "smokeTestLocalCommand.ts")], { env: { DESK_URL: deskUrl, COOKIE_JAR: session.cookieJar } });
    const expiries: unknown = JSON.parse(session.call("-H", "X-CSRF: 1", `${deskUrl}/api/instruments/underlyings/${underlyingSymbol}/expiries`) || "null");
    const expiry = nearestExpiryOf(expiries, new Date().toISOString().slice(0, 10));
    if (expiry === undefined) {
      throw new Error(`no listed expiry of ${underlyingSymbol} to watch`);
    }
    const cookie = sessionCookieOf(readFileSync(session.cookieJar, "utf8"));
    const watchOutput = output(process.execPath, [join(repositoryRoot, "eng", "watchOptionChainCommand.ts"), deskUrl, cookie, underlyingSymbol, expiry, `${watchSeconds}`], {
      env: chainWatchEnvironmentOf(deskUrl),
    });
    const problems = deliveryProblemsOf(chainWatchOf(watchOutput));
    if (problems.length > 0) {
      throw new Error(`delivery not verified on ${underlyingSymbol} ${expiry}: ${problems.join("; ")}`);
    }
    console.log(`Delivery verified: ${underlyingSymbol} ${expiry} streams theoretical values on a fresh spot`);
  } finally {
    session.close();
  }
}

if (import.meta.main) {
  verifyDelivery(process.env.DESK_URL ?? "https://pricing.localtest.me:8443", process.env.VERIFY_UNDERLYING ?? "BTC");
}
