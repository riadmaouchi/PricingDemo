import { spawn } from "node:child_process";
import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { installedTool } from "./installedTools.ts";
import { outputOrNothing, pause, repositoryRoot, stateDirectory } from "./externalCommands.ts";
import { podUsageLines } from "./platformResilience.ts";
import { syncWorkstationClock } from "./workstationClock.ts";
import { clusterNodes } from "./workstationNodes.ts";

const deskUrl = process.env.DESK_URL ?? "https://pricing.localtest.me:8443";
const [tradersArgument = "50", holdArgument = "120"] = process.argv.slice(2);
const traders = Number(tradersArgument);
const holdSeconds = Number(holdArgument);
const rampSeconds = Number(process.env.RAMP_SECONDS ?? "60");
const samples = Number(process.env.SAMPLES ?? "3");
const results = join(stateDirectory, "load");
process.env.KUBECONFIG ??= join(stateDirectory, "pricing.kubeconfig");

function printUsage(): void {
  const worker = clusterNodes().find((node) => node.includes("worker"));
  const stats = worker ? outputOrNothing("podman", ["exec", worker, "crictl", "stats", "-o", "json"]) : "";
  for (const line of stats ? podUsageLines(JSON.parse(stats)) : []) {
    console.log(line);
  }
}

if (traders > 200) {
  console.error("The workstation realm holds 200 load test traders (identity.loadTestTraders)");
  process.exit(2);
}
await syncWorkstationClock();
mkdirSync(results, { recursive: true });
console.log("At rest:");
printUsage();
const load = spawn(installedTool("mise"), ["exec", "--", "k6", "run", "--quiet", "--summary-export", join(results, "summary.json"), join(repositoryRoot, "web", "load", "deskTraders.ts")], {
  stdio: "inherit",
  env: { ...process.env, DESK_URL: deskUrl, TRADERS: `${traders}`, RAMP_SECONDS: `${rampSeconds}`, HOLD_SECONDS: `${holdSeconds}` },
});
const finished = new Promise<number>((resolve) => load.on("exit", (code) => resolve(code ?? 1)));
await pause(rampSeconds);
for (let sample = 1; sample <= samples; sample++) {
  console.log(`With ${traders} traders, sample ${sample}/${samples}:`);
  printUsage();
  if (sample < samples) {
    await pause(holdSeconds / samples);
  }
}
process.exitCode = await finished;
