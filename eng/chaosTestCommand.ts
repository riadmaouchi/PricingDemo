import { spawn } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { output, pause, repositoryRoot, run, succeeds } from "./externalCommands.ts";
import { experimentDocument, sessionCookieOf } from "./platformResilience.ts";

const kubeContext = process.env.KUBE_CONTEXT ?? output("kubectl", ["config", "current-context"]);
const deskUrl = process.env.DESK_URL ?? "https://pricing.localtest.me";
const underlyingSymbol = process.env.CHAOS_UNDERLYING ?? "BTC";
const expiryDate = process.env.CHAOS_EXPIRY;
if (!expiryDate) {
  throw new Error("set CHAOS_EXPIRY to a listed expiry date, for example 2026-12-25");
}
const maximumGapSeconds = process.env.CHAOS_MAXIMUM_GAP_SECONDS ?? "15";
const observationSeconds = process.env.CHAOS_OBSERVATION_SECONDS ?? "120";
const experiments = (process.env.CHAOS_EXPERIMENTS ?? "kill-one-pricing-silo kill-one-gateway kill-instruments-database-primary slow-messaging-broker partition-silos-from-reference-data saturate-one-silo-cpu").split(/\s+/).filter(Boolean);
const experimentsFile = join(repositoryRoot, "deploy", "chaos", "experiments.yaml");
const cookieDirectory = mkdtempSync(join(tmpdir(), "chaos-"));
const cookieJar = join(cookieDirectory, "cookies");

const watcherExitCode = (child: ReturnType<typeof spawn>) => new Promise<number>((resolve) => child.on("exit", (code) => resolve(code ?? 1)));

let failures = 0;
try {
  output(process.execPath, [join("eng", "smokeTestLocalCommand.ts")], { cwd: repositoryRoot, env: { DESK_URL: deskUrl, COOKIE_JAR: cookieJar } });
  const sessionCookie = sessionCookieOf(readFileSync(cookieJar, "utf8"));
  for (const experiment of experiments) {
    console.log(`\n▶ ${experiment} (observing ${observationSeconds} s, tolerated gap ${maximumGapSeconds} s)`);
    const watcher = spawn(process.execPath, [join(repositoryRoot, "eng", "watchOptionChainCommand.ts"), deskUrl, sessionCookie, underlyingSymbol, expiryDate, observationSeconds, maximumGapSeconds], { stdio: "inherit" });
    const survived = watcherExitCode(watcher);
    await pause(15);
    const document = experimentDocument(readFileSync(experimentsFile, "utf8"), experiment);
    if (document === undefined) {
      throw new Error(`no experiment named ${experiment} in ${experimentsFile}`);
    }
    run("kubectl", ["--context", kubeContext, "-n", "pricing", "apply", "-f", "-"], { input: document });
    if ((await survived) === 0) {
      console.log(`  ✔ trader stream survived ${experiment}`);
    } else {
      console.log(`  ✘ trader stream did not survive ${experiment}`);
      failures++;
    }
    succeeds("kubectl", ["--context", kubeContext, "-n", "pricing", "delete", "podchaos,networkchaos,stresschaos", experiment, "--ignore-not-found"]);
    await pause(20);
  }
} finally {
  rmSync(cookieDirectory, { recursive: true, force: true });
  succeeds("kubectl", ["--context", kubeContext, "-n", "pricing", "delete", "-f", experimentsFile, "--ignore-not-found"]);
}
process.exitCode = failures;
