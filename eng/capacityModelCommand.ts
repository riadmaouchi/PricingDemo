import { readFileSync } from "node:fs";
import { parseArgs } from "node:util";
import { type CapacityMeasurement, capacityProjection } from "./platformFootprint.ts";
import { confinedPath } from "./workspacePaths.ts";

const { values, positionals } = parseArgs({
  allowPositionals: true,
  options: { instruments: { type: "string", multiple: true }, "listings-per-instrument": { type: "string", default: "1" }, "feeder-pairs": { type: "string", default: "4" } },
});
const [measurementArgument] = positionals;
if (!measurementArgument) {
  throw new Error("usage: capacityModelCommand.ts <measurement file> [--instruments N]... [--listings-per-instrument 1] [--feeder-pairs 4]");
}
const measurement = JSON.parse(readFileSync(confinedPath(measurementArgument), "utf8")) as CapacityMeasurement;
for (const instruments of (values.instruments ?? ["1000", "10000", "100000", "1200000"]).map(Number)) {
  console.log(JSON.stringify(capacityProjection(measurement, instruments, Number(values["listings-per-instrument"]), Number(values["feeder-pairs"]))));
}
