import { readFileSync, writeFileSync } from "node:fs";
import { parseArgs } from "node:util";
import { linesOf, output, pause } from "./externalCommands.ts";
import { footprintOf, footprintOverspent, type Sample, sampleOf } from "./platformFootprint.ts";
import { confinedPath } from "./workspacePaths.ts";

const { values, positionals } = parseArgs({ allowPositionals: true, options: { samples: { type: "string", default: "12" }, interval: { type: "string", default: "5" }, record: { type: "boolean", default: false } } });
const [budgetArgument] = positionals;
if (!budgetArgument) {
  throw new Error("usage: platformFootprintCommand.ts <budget file> [--samples 12] [--interval 5] [--record]");
}
const budgetFile = confinedPath(budgetArgument);
const nodes = linesOf(output("podman", ["ps", "--format", "{{.Names}}"])).filter((name) => name.startsWith("pricing-") && !["pricing-lb", "pricing-registry", "pricing-gateway-proxy"].includes(name));
const samples: Sample[] = [];
for (let index = 0; index < Number(values.samples); index++) {
  samples.push(sampleOf(nodes.map((node) => JSON.parse(output("podman", ["exec", node, "crictl", "stats", "-o", "json"])))));
  if (index < Number(values.samples) - 1) {
    await pause(Number(values.interval));
  }
}
const measured = footprintOf(samples);
console.log(JSON.stringify(measured, null, 2));
if (values.record) {
  writeFileSync(budgetFile, `${JSON.stringify(measured, null, 2)}\n`);
  console.log(`footprint budget recorded for ${Object.keys(measured).length} containers`);
} else {
  const findings = footprintOverspent(JSON.parse(readFileSync(budgetFile, "utf8")), measured);
  for (const finding of findings) {
    console.log(finding);
  }
  process.exitCode = findings.length === 0 ? 0 : 1;
}
