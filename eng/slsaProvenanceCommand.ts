import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { parseArgs } from "node:util";
import { type PublishedImage, provenancePredicate } from "./slsaProvenance.ts";
import { confinedPath } from "./workspacePaths.ts";

const { values, positionals } = parseArgs({
  allowPositionals: true,
  options: {
    registry: { type: "string" },
    tag: { type: "string" },
    "source-digest": { type: "string" },
    "invocation-id": { type: "string" },
    "started-on": { type: "string" },
    "finished-on": { type: "string" },
  },
});
const [imagesJson, outputDirectory] = positionals;
const required = (name: keyof typeof values) => {
  const value = values[name];
  if (!value) {
    throw new Error(`--${name} is required`);
  }
  return value;
};
if (!imagesJson || !outputDirectory) {
  throw new Error("usage: slsaProvenanceCommand.ts <images JSON> <output directory> --registry --tag --source-digest --invocation-id --started-on --finished-on");
}
const run = {
  registry: required("registry"),
  tag: required("tag"),
  sourceDigest: required("source-digest"),
  invocationId: required("invocation-id"),
  startedOn: required("started-on"),
  finishedOn: required("finished-on"),
};
const images = JSON.parse(imagesJson) as PublishedImage[];
const output = confinedPath(outputDirectory);
mkdirSync(output, { recursive: true });
for (const image of images) {
  writeFileSync(join(output, `${image.name}.provenance.json`), `${JSON.stringify(provenancePredicate(image, run), null, 2)}\n`);
}
console.error(`wrote ${images.length} provenance predicates`);
