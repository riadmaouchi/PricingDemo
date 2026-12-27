import http from "k6/http";
import { Counter, Trend } from "k6/metrics";
import type { Options } from "k6/options";
import { type DeskSession, signIn } from "./deskSession.ts";

const deskUrl = __ENV.DESK_URL ?? "https://pricing.localtest.me:8443";
const trader = __ENV.BACKTEST_TRADER ?? "load-trader-200";
const durationSeconds = Number(__ENV.DURATION_SECONDS ?? "60");
const underlyingSymbol = __ENV.UNDERLYING ?? "BTC";
const longestAnswer = "120s";
const replayedHedgeHours = 24;
const replayedRequestMinutes = 30;

const backtestDuration = new Trend("desk_backtest_duration", true);
const backtests = new Counter("desk_backtests");
const failures = new Counter("desk_backtest_failures");

export const options: Options = {
  insecureSkipTLSVerify: true,
  noCookiesReset: true,
  scenarios: {
    backtests: {
      executor: "constant-vus",
      vus: 1,
      duration: `${durationSeconds}s`,
      gracefulStop: longestAnswer,
    },
  },
  thresholds: { desk_backtest_failures: ["count==0"], desk_backtests: ["count>0"] },
};

let session: DeskSession | null = null;

function run(signedIn: DeskSession, comparison: string, request: object) {
  const answer = http.post(`${deskUrl}/api/backtests/${comparison}`, JSON.stringify(request), {
    jar: signedIn.jar,
    headers: { "X-CSRF": "1", "Content-Type": "application/json" },
    tags: { name: comparison },
    timeout: longestAnswer,
  });
  if (answer.status !== 200) {
    failures.add(1, { comparison });
    console.warn(`${comparison}: HTTP ${answer.status} ${String(answer.body).slice(0, 200)}`);
    return;
  }
  backtests.add(1, { comparison });
  backtestDuration.add(answer.timings.duration, { comparison });
}

export default function replayWithoutPause() {
  if (session === null) {
    const signedIn = signIn(deskUrl, trader, trader);
    if (typeof signedIn === "string") {
      failures.add(1);
      throw new Error(signedIn);
    }
    session = signedIn;
  }
  const endsAt = Date.now() - 2 * 60_000;
  run(session, "hedge-comparisons", {
    underlyingSymbol,
    side: "Buy",
    units: 10,
    startsAt: new Date(endsAt - replayedHedgeHours * 3_600_000).toISOString(),
    endsAt: new Date(endsAt).toISOString(),
    settings: [
      { strategy: "Twap" },
      { strategy: "Vwap" },
      { strategy: "Pov", participationRate: 0.05 },
      { strategy: "Pov", participationRate: 0.1 },
    ],
  });
  run(session, "quoting-rules-comparisons", {
    underlyingSymbol,
    from: new Date(endsAt - replayedRequestMinutes * 60_000).toISOString(),
    before: new Date(endsAt).toISOString(),
    settings: [1, 2, 3, 4].map((halfSpreadInTicks) => ({ rules: [{ halfSpreadInTicks }] })),
  });
}
