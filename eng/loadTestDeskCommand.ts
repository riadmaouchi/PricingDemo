import { spawn } from "node:child_process";
import { mkdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { backtestsStartAfterSeconds } from "../web/load/deskPhases.ts";
import { type LoadSummary, quotingBesideBacktests } from "./deskLoadPhases.ts";
import { installedTool } from "./installedTools.ts";
import { outputOrNothing, pause, repositoryRoot, stateDirectory } from "./externalCommands.ts";
import { podUsageLines } from "./platformResilience.ts";
import { syncWorkstationClock } from "./workstationClock.ts";
import { clusterNodes } from "./workstationNodes.ts";

const deskUrl = process.env.DESK_URL ?? "https://pricing.localtest.me:8443";
const runsBacktests = process.argv.includes("--with-backtests");
const [tradersArgument = "50", holdArgument = "120"] = process.argv.slice(2).filter((argument) => !argument.startsWith("--"));
const traders = Number(tradersArgument);
const holdSeconds = Number(holdArgument);
const rampSeconds = Number(process.env.RAMP_SECONDS ?? "60");
const samples = Number(process.env.SAMPLES ?? "3");
const results = join(stateDirectory, "load");
const mostTraders = runsBacktests ? 199 : 200;
process.env.KUBECONFIG ??= join(stateDirectory, "pricing.kubeconfig");

function printUsage(): void {
  const worker = clusterNodes().find((node) => node.includes("worker"));
  const stats = worker ? outputOrNothing("podman", ["exec", worker, "crictl", "stats", "-o", "json"]) : "";
  for (const line of stats ? podUsageLines(JSON.parse(stats)) : []) {
    console.log(line);
  }
}

function k6(script: string, summary: string, environment: Record<string, string>): Promise<number> {
  const run = spawn(installedTool("mise"), ["exec", "--", "k6", "run", "--quiet", "--summary-export", join(results, summary), join(repositoryRoot, "web", "load", script)], {
    stdio: "inherit",
    env: { ...process.env, DESK_URL: deskUrl, ...environment },
  });
  return new Promise((resolve) => run.on("exit", (code) => resolve(code ?? 1)));
}

async function backtestsBesideTheTraders(): Promise<number> {
  await pause(backtestsStartAfterSeconds({ rampSeconds, holdSeconds, runsBacktests }));
  console.log("A trader now runs one backtest after another:");
  return k6("deskBacktests.ts", "backtests.json", { DURATION_SECONDS: `${holdSeconds / 2}` });
}

if (traders > mostTraders) {
  console.error(`The workstation realm holds 200 load test traders (identity.loadTestTraders), the last one runs the backtests: at most ${mostTraders} here`);
  process.exit(2);
}
await syncWorkstationClock();
mkdirSync(results, { recursive: true });
console.log("At rest:");
printUsage();
const finished = Promise.all([
  k6("deskTraders.ts", "summary.json", { TRADERS: `${traders}`, RAMP_SECONDS: `${rampSeconds}`, HOLD_SECONDS: `${holdSeconds}`, RUNS_BACKTESTS: runsBacktests ? "1" : "0" }),
  ...(runsBacktests ? [backtestsBesideTheTraders()] : []),
]);
await pause(rampSeconds);
for (let sample = 1; sample <= samples; sample++) {
  console.log(`With ${traders} traders, sample ${sample}/${samples}:`);
  printUsage();
  if (sample < samples) {
    await pause(holdSeconds / samples);
  }
}
const exitCodes = await finished;
if (runsBacktests) {
  for (const line of quotingBesideBacktests(JSON.parse(readFileSync(join(results, "summary.json"), "utf8")) as LoadSummary)) {
    console.log(line);
  }
}
process.exitCode = Math.max(...exitCodes);
