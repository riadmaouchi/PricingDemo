import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { deliverWithStageTimings } from "./createWorkstationPlatformCommand.ts";
import { stateDirectory } from "./externalCommands.ts";

const descriptions: Record<string, string> = { monitoring: "Workstation monitoring", profiling: "Continuous profiling" };
const [component = "", choice = ""] = process.argv.slice(2);
const description = descriptions[component];
if (description === undefined || (choice !== "on" && choice !== "off")) {
  const file = join(stateDirectory, component);
  const current = component in descriptions && existsSync(file) ? readFileSync(file, "utf8").trim() : "off";
  console.error(`usage: mise run platform:${component || "monitoring"} on|off (currently ${current})`);
  process.exit(2);
}
mkdirSync(stateDirectory, { recursive: true });
writeFileSync(join(stateDirectory, component), `${choice}\n`);
console.log(`${description} ${choice}; delivering the platform (images already built are reused)`);
process.env.PRICING_DELIVERY = "update";
await deliverWithStageTimings();
