import { spawn } from "node:child_process";
import { mkdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { companyStartsAfterSeconds } from "../web/load/deskPhases.ts";
import { type LoadSummary, quotingBeside } from "./deskLoadPhases.ts";
import { installedTool } from "./installedTools.ts";
import { outputOrNothing, pause, repositoryRoot, stateDirectory } from "./externalCommands.ts";
import { podUsageLines } from "./platformResilience.ts";
import { syncWorkstationClock } from "./workstationClock.ts";
import { clusterNodes } from "./workstationNodes.ts";

const deskUrl = process.env.DESK_URL ?? "https://pricing.localtest.me:8443";
const companies = {
  "--with-backtests": { told: "backtests", script: "deskBacktests.ts", summary: "backtests.json", traders: 1, starts: "A trader now runs one backtest after another:" },
  "--with-assistant": { told: "the assistant", script: "deskAssistant.ts", summary: "assistant.json", traders: 10, starts: "Ten traders now use the assistant, which watches the desk for them:" },
} as const;
const company = Object.entries(companies).find(([option]) => process.argv.includes(option))?.[1] ?? null;
const [tradersArgument = "50", holdArgument = "120"] = process.argv.slice(2).filter((argument) => !argument.startsWith("--"));
const traders = Number(tradersArgument);
const holdSeconds = Number(holdArgument);
const rampSeconds = Number(process.env.RAMP_SECONDS ?? "60");
const samples = Number(process.env.SAMPLES ?? "3");
const results = join(stateDirectory, "load");
const mostTraders = 200 - (company?.traders ?? 0);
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

function asksASimulatedModel(): boolean {
  return outputOrNothing("kubectl", ["--namespace", "pricing", "get", "deployment", "trader-agent-api", "--output", String.raw`jsonpath={.spec.template.spec.containers[0].env[?(@.name=="TraderAgent__SimulatesTheModel")].value}`]).trim() === "true";
}

async function besideTheTraders({ script, summary, starts }: NonNullable<typeof company>): Promise<number> {
  await pause(companyStartsAfterSeconds({ rampSeconds, holdSeconds, isAccompanied: true }));
  console.log(starts);
  return k6(script, summary, { DURATION_SECONDS: `${holdSeconds / 2}` });
}

if (traders > mostTraders) {
  console.error(`The workstation realm holds 200 load test traders (identity.loadTestTraders), the last ones are kept for what runs beside the load: at most ${mostTraders} here`);
  process.exit(2);
}
if (company === companies["--with-assistant"] && !asksASimulatedModel()) {
  console.error("The assistant of this platform is off or asks a real model, whose answers are billed: turn the simulated one on with `mise run platform:assistant on`");
  process.exit(2);
}
await syncWorkstationClock();
mkdirSync(results, { recursive: true });
console.log("At rest:");
printUsage();
const finished = Promise.all([
  k6("deskTraders.ts", "summary.json", { TRADERS: `${traders}`, RAMP_SECONDS: `${rampSeconds}`, HOLD_SECONDS: `${holdSeconds}`, IS_ACCOMPANIED: company ? "1" : "0" }),
  ...(company ? [besideTheTraders(company)] : []),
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
if (company) {
  for (const line of quotingBeside(company.told, JSON.parse(readFileSync(join(results, "summary.json"), "utf8")) as LoadSummary)) {
    console.log(line);
  }
}
process.exitCode = Math.max(...exitCodes);
