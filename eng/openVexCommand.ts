import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { parseArgs } from "node:util";
import { type Assessment, documentOf, findingsOf, staleAssessments, type TrivyReport, validated } from "./openVex.ts";
import { confinedPath } from "./workspacePaths.ts";

const { values, positionals } = parseArgs({ allowPositionals: true, options: { timestamp: { type: "string" }, validate: { type: "boolean", default: false } } });
const readJson = (path: string) => JSON.parse(readFileSync(confinedPath(path), "utf8"));

if (values.validate) {
  const [assessmentsFile] = positionals;
  if (!assessmentsFile) {
    throw new Error("usage: openVexCommand.ts --validate <assessments file>");
  }
  validated(readJson(assessmentsFile).assessments as Assessment[]);
  console.log("every assessment states its reasons");
} else {
  const [imagesJson, assessmentsFile, outputDirectory] = positionals;
  if (!imagesJson || !assessmentsFile || !outputDirectory || !values.timestamp) {
    throw new Error("usage: openVexCommand.ts <images JSON> <assessments file> <output directory> --timestamp <instant>");
  }
  const assessments = validated(readJson(assessmentsFile).assessments as Assessment[]);
  const images = JSON.parse(imagesJson) as { name: string; reference: string; report: string }[];
  const reports = new Map(images.map((image) => [image.name, readJson(image.report) as TrivyReport]));
  const stale = staleAssessments(assessments, new Map([...reports].map(([name, report]) => [name, findingsOf(report)])));
  if (stale.length > 0) {
    console.error(`Assessments no longer matching any finding, remove them: ${stale.join("; ")}`);
    process.exitCode = 1;
  } else {
    const output = confinedPath(outputDirectory);
    mkdirSync(output, { recursive: true });
    for (const image of images) {
      const report = reports.get(image.name) ?? {};
      writeFileSync(join(output, `${image.name}.openvex.json`), `${JSON.stringify(documentOf(image.name, image.reference, report, assessments, values.timestamp), null, 2)}\n`);
    }
  }
}
