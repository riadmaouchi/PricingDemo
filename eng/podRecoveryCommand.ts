import { spawn } from "node:child_process";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { chainWatchEnvironmentOf, nearestExpiryOf } from "./deliveryVerification.ts";
import { DeskHttpSession } from "./deskHttpSession.ts";
import { announce, linesOf, output, pause, repositoryRoot, run } from "./externalCommands.ts";
import { sessionCookieOf } from "./platformResilience.ts";
import { type ObservedRecovery, observedRecoveryOf, podFailures, recoveryProblemOf, recoveryReport } from "./podRecovery.ts";

const underlyingSymbol = "BTC";
const secondsBeforeTheFailure = 10;
const secondsAfterTheTolerance = 20;
const deskUrl = process.env.DESK_URL;
const kubeContext = process.env.KUBE_CONTEXT;
if (!deskUrl || !kubeContext) {
  throw new Error("this command kills pods: set DESK_URL and KUBE_CONTEXT to the platform it may break");
}

const kubectl = (...args: string[]) => ["--context", kubeContext, "--namespace", "pricing", ...args];

function watchedChain(cookie: string, expiry: string, seconds: number): Promise<string> {
  const watch = spawn(process.execPath, [join(repositoryRoot, "eng", "watchOptionChainCommand.ts"), deskUrl ?? "", cookie, underlyingSymbol, expiry, `${seconds}`], {
    env: { ...process.env, ...chainWatchEnvironmentOf(deskUrl ?? "") },
    stdio: ["ignore", "pipe", "inherit"],
  });
  let told = "";
  watch.stdout.setEncoding("utf8").on("data", (text: string) => {
    told += text;
  });
  return new Promise((resolve) => watch.on("close", () => resolve(told)));
}

const session = new DeskHttpSession();
const expiriesOnceTheDeskAnswers = () =>
  session.call("--fail", "--retry", "60", "--retry-delay", "1", "--retry-all-errors", "--max-time", "5", "-H", "X-CSRF: 1", `${deskUrl}/api/instruments/underlyings/${underlyingSymbol}/expiries`);

try {
  output(process.execPath, [join(repositoryRoot, "eng", "smokeTestLocalCommand.ts")], { env: { DESK_URL: deskUrl, COOKIE_JAR: session.cookieJar } });
  const expiries: unknown = JSON.parse(expiriesOnceTheDeskAnswers() || "null");
  const threeDaysAhead = new Date(Date.now() + 3 * 86_400_000).toISOString().slice(0, 10);
  const expiry = nearestExpiryOf(expiries, threeDaysAhead);
  if (expiry === undefined) {
    throw new Error(`no listed expiry of ${underlyingSymbol} to watch`);
  }
  const cookie = sessionCookieOf(readFileSync(session.cookieJar, "utf8"));
  const recoveries: ObservedRecovery[] = [];
  for (const failure of podFailures) {
    const pods = linesOf(output("kubectl", kubectl("get", "pods", "--selector", failure.selector, "--field-selector", "status.phase=Running", "--output", "name")));
    const [lost] = pods;
    if (lost === undefined) {
      throw new Error(`no running pod of ${failure.name} (${failure.selector})`);
    }
    expiriesOnceTheDeskAnswers();
    announce(`Losing ${failure.name}: ${lost}, one of ${pods.length}`);
    const watching = watchedChain(cookie, expiry, secondsBeforeTheFailure + failure.toleratedGapSeconds + secondsAfterTheTolerance);
    await pause(secondsBeforeTheFailure);
    run("kubectl", kubectl("delete", lost, "--grace-period=0", "--force"));
    recoveries.push(observedRecoveryOf(failure, pods.length, await watching));
    run("kubectl", kubectl("wait", "--for=condition=Ready", "pod", "--selector", failure.selector, "--timeout=5m"));
  }
  console.log(`\n${recoveryReport(recoveries)}\n`);
  const problems = recoveries.flatMap((recovery) => recoveryProblemOf(recovery) ?? []);
  if (problems.length > 0) {
    throw new Error(problems.join("\n"));
  }
} finally {
  session.close();
}
