import { readFileSync } from "node:fs";
import { parseArgs } from "node:util";
import { type CapacityMeasurement, capacityProjection } from "./platformFootprint.ts";
import { repositoryRoot } from "./externalCommands.ts";
import { join } from "node:path";

const { values } = parseArgs({
  options: { instruments: { type: "string", multiple: true }, "listings-per-instrument": { type: "string", default: "1" }, "feeder-pairs": { type: "string", default: "4" } },
});
const measurement = JSON.parse(readFileSync(join(repositoryRoot, "docs", "capacity-measurement.json"), "utf8")) as CapacityMeasurement;
for (const instruments of (values.instruments ?? ["1000", "10000", "100000", "1200000"]).map(Number)) {
  console.log(JSON.stringify(capacityProjection(measurement, instruments, Number(values["listings-per-instrument"]), Number(values["feeder-pairs"]))));
}
