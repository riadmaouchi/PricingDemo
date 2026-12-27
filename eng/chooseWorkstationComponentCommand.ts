import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { deliverWithStageTimings } from "./createWorkstationPlatformCommand.ts";
import { stateDirectory } from "./externalCommands.ts";

const components: Readonly<Record<string, { file: string; description: string }>> = { monitoring: { file: "monitoring", description: "Workstation monitoring" }, profiling: { file: "profiling", description: "Continuous profiling" }, assistant: { file: "assistant", description: "Desk assistant over a simulated model" } };
const [component = "", choice = ""] = process.argv.slice(2);
const chosen = components[component];
if (chosen === undefined || (choice !== "on" && choice !== "off")) {
  const file = chosen ? join(stateDirectory, chosen.file) : "";
  const current = file && existsSync(file) ? readFileSync(file, "utf8").trim() : "off";
  console.error(`usage: mise run platform:${component || "monitoring"} on|off (currently ${current})`);
  process.exit(2);
}
mkdirSync(stateDirectory, { recursive: true });
writeFileSync(join(stateDirectory, chosen.file), `${choice}\n`);
console.log(`${chosen.description} ${choice}; delivering the platform (images already built are reused)`);
process.env.PRICING_DELIVERY = "update";
await deliverWithStageTimings();
