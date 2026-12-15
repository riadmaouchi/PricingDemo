import { parseArgs } from "node:util";
import { type PublishedImage, provenancePredicate } from "./slsaProvenance.ts";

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
const required = (name: keyof typeof values) => {
  const value = values[name];
  if (!value) {
    throw new Error(`--${name} is required`);
  }
  return value;
};
const [imagesJson] = positionals;
if (!imagesJson) {
  throw new Error("usage: slsaProvenanceCommand.ts <images JSON> --registry --tag --source-digest --invocation-id --started-on --finished-on > predicates.json");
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
console.log(JSON.stringify(Object.fromEntries(images.map((image) => [image.name, provenancePredicate(image, run)]))));
