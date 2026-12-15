import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { parseArgs } from "node:util";
import { type Assessment, documentOf, findingsOf, staleAssessments, type TrivyReport, validated } from "./openVex.ts";

const assessmentsFile = join(process.cwd(), "deploy", "vex", "assessments.json");
const reportsDirectory = join(process.cwd(), "vex-reports");
const { values, positionals } = parseArgs({ allowPositionals: true, options: { timestamp: { type: "string" }, validate: { type: "boolean", default: false } } });
const assessments = validated(JSON.parse(readFileSync(assessmentsFile, "utf8")).assessments as Assessment[]);

if (values.validate) {
  console.log(`${assessments.length} assessments state their reasons`);
} else {
  const [referencesJson] = positionals;
  if (!referencesJson || !values.timestamp || !existsSync(reportsDirectory)) {
    throw new Error("usage: openVexCommand.ts <JSON of image name to published reference> --timestamp <instant> > documents.json, with one Trivy report per image in vex-reports/<image>.json");
  }
  const references = JSON.parse(referencesJson) as Record<string, string>;
  const reports = new Map(
    readdirSync(reportsDirectory)
      .filter((file) => file.endsWith(".json"))
      .map((file) => [file.slice(0, -".json".length), JSON.parse(readFileSync(join(reportsDirectory, file), "utf8")) as TrivyReport]),
  );
  const stale = staleAssessments(assessments, new Map([...reports].map(([name, report]) => [name, findingsOf(report)])));
  if (stale.length > 0) {
    console.error(`Assessments no longer matching any finding, remove them: ${stale.join("; ")}`);
    process.exitCode = 1;
  } else {
    console.log(JSON.stringify(Object.fromEntries([...reports].map(([name, report]) => [name, documentOf(name, references[name] ?? "", report, assessments, values.timestamp ?? "")]))));
  }
}
